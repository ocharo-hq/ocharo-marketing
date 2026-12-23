import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiFailureFactory } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { feedbackBus } from '@ocharomarketing/connect/Feedback';

import {
  analysis,
  answer,
  button,
  closePages,
  hasButton,
  openPage,
  press,
  productsDesk,
  question,
} from './helpers/ProductsDesk';

beforeEach(() => {
  vi.spyOn(feedbackBus, 'notify');
});
afterEach(closePages);

const first = analysis('first');
const second = analysis('second');

async function review(desk = productsDesk()) {
  desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.ok([first, second]));
  const page = await openPage('/products', desk);
  await press(page.wrapper, 'Analyse image');
  return { ...page, desk };
}

const reviewText = (wrapper: VueWrapper) => (wrapper.get('#review-text').element as HTMLTextAreaElement).value;

describe('a refused analysis request', () => {
  it('is told again each time it is refused', async () => {
    const { wrapper, desk } = await review();
    await wrapper.get('input[type=checkbox]').setValue(true);
    await wrapper.get('textarea[maxlength="2000"], textarea').setValue('x'.repeat(2001));
    await press(wrapper, 'Analyse images');
    await press(wrapper, 'Analyse images');
    expect(desk.analyzeSources).not.toHaveBeenCalled();
    const told = vi.mocked(feedbackBus.notify).mock.calls.map(([notice]) => notice.description);
    expect(told).toEqual(Array(2).fill('The note must not exceed 2000 characters.'));
  });
});

describe('reviewed analysis text', () => {
  it('is kept until the operator answers, when another record is chosen', async () => {
    const { wrapper } = await review();
    await wrapper.get('#review-text').setValue('Mine');

    await press(wrapper, 'second.png');
    expect(question()).not.toBeNull();
    expect(reviewText(wrapper)).toBe('Mine');
    await answer('Continue editing');
    expect(reviewText(wrapper)).toBe('Mine');

    await press(wrapper, 'second.png');
    await answer('Leave without saving');
    expect(reviewText(wrapper)).toBe('Suggestion second');
  });

  it('survives the record already selected being chosen again', async () => {
    const { wrapper } = await review();
    await wrapper.get('#review-text').setValue('Mine');
    await press(wrapper, 'first.png');
    expect(question()).toBeNull();
    expect(reviewText(wrapper)).toBe('Mine');
  });

  it('is not replaced by an analysis that finishes', async () => {
    const { wrapper, desk } = await review();
    const third = analysis('third');
    desk.analyzeSources.mockResolvedValueOnce(ResultExtensions.ok(third));
    desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.ok([third, first, second]));
    await wrapper.get('#review-text').setValue('Mine');
    await wrapper.get('input[type=checkbox]').setValue(true);

    await press(wrapper, 'Analyse images');

    expect(reviewText(wrapper)).toBe('Mine');
    expect(question()).not.toBeNull();
    await answer('Continue editing');
    expect(reviewText(wrapper)).toBe('Mine');
    expect(hasButton(wrapper, 'third.png · Ready for review')).toBe(true);
  });

  it('survives a tab switch and holds the page until the operator answers', async () => {
    const { wrapper, router } = await review();
    await wrapper.get('#review-text').setValue('Mine');
    await press(wrapper, 'Products');
    await press(wrapper, 'Analyse image');
    expect(reviewText(wrapper)).toBe('Mine');

    void router.push('/posts/new');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/products');
    await answer('Leave without saving');
    expect(router.currentRoute.value.path).toBe('/posts/new');
  });

  it('follows the saved history while the operator has typed nothing', async () => {
    const { wrapper, desk } = await review();
    const saved = analysis('first', { revision: 3, status: 'reviewed', reviewedText: 'Saved elsewhere' });
    desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.ok([saved, second]));
    await press(wrapper, 'Saved history');
    expect(reviewText(wrapper)).toBe('Saved elsewhere');
  });

  it('holds the page for a typed analysis instruction too', async () => {
    const { wrapper, router } = await review();
    await wrapper.get('#analysis-prompt').setValue('Name the colour and the cut');
    void router.push('/posts/new');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/products');
    expect(question()).not.toBeNull();
  });
});

describe('a saved review another operator changed', () => {
  async function conflict() {
    const page = await review();
    page.desk.reviewSourceAnalysis.mockResolvedValueOnce(
      ResultExtensions.fail({ ...ApiFailureFactory.create('transport'), code: 'http', status: 409 }),
    );
    const theirs = analysis('first', { revision: 3, status: 'reviewed', reviewedText: 'Theirs' });
    page.desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.ok([theirs, second]));
    await page.wrapper.get('#review-text').setValue('Mine');
    await press(page.wrapper, 'Save reviewed text');
    return page;
  }

  it('keeps the typed text and saves it on the new revision', async () => {
    const { wrapper, desk } = await conflict();
    expect(reviewText(wrapper)).toBe('Mine');
    expect(wrapper.text()).toContain('Theirs');
    expect(button(wrapper, 'Save reviewed text').attributes('disabled')).toBeDefined();

    desk.reviewSourceAnalysis.mockResolvedValueOnce(
      ResultExtensions.ok(analysis('first', { revision: 4, status: 'reviewed', reviewedText: 'Mine' })),
    );
    await press(wrapper, 'Keep mine');
    expect(desk.reviewSourceAnalysis).toHaveBeenLastCalledWith('first', 3, 'Mine');
  });

  it('takes the other text on request', async () => {
    const { wrapper } = await conflict();
    await press(wrapper, 'Take theirs');
    expect(reviewText(wrapper)).toBe('Theirs');
    expect(hasButton(wrapper, 'Keep mine')).toBe(false);
  });
});

describe('a saved review whose answer was lost', () => {
  it('is taken over by the next save, with what was typed since', async () => {
    const { wrapper, desk } = await review();
    desk.reviewSourceAnalysis.mockResolvedValueOnce(ResultExtensions.fail(ApiFailureFactory.create('transport')));
    await wrapper.get('#review-text').setValue('Mine');
    await press(wrapper, 'Save reviewed text');
    expect(reviewText(wrapper)).toBe('Mine');

    const own = analysis('first', { revision: 3, status: 'reviewed', reviewedText: 'Mine' });
    const saved = analysis('first', { revision: 4, status: 'reviewed', reviewedText: 'Mine, and more' });
    desk.reviewSourceAnalysis.mockResolvedValueOnce(
      ResultExtensions.fail({ ...ApiFailureFactory.create('transport'), code: 'http', status: 409 }),
    );
    desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.ok([own, second]));
    desk.reviewSourceAnalysis.mockResolvedValueOnce(ResultExtensions.ok(saved));
    desk.getSourceAnalyses.mockResolvedValue(ResultExtensions.ok([saved, second]));
    await wrapper.get('#review-text').setValue('Mine, and more');
    await press(wrapper, 'Save reviewed text');
    expect(hasButton(wrapper, 'Keep mine')).toBe(false);
    expect(desk.reviewSourceAnalysis).toHaveBeenLastCalledWith('first', 3, 'Mine, and more');
    expect(reviewText(wrapper)).toBe('Mine, and more');
  });
});

describe('a suggestion accepted as it is', () => {
  it('is not accepted over the text someone else saved meanwhile', async () => {
    const { wrapper, desk } = await review();
    const theirs = analysis('first', { revision: 3, status: 'reviewed', reviewedText: 'Theirs' });
    desk.reviewSourceAnalysis.mockResolvedValueOnce(
      ResultExtensions.fail({ ...ApiFailureFactory.create('transport'), code: 'http', status: 409 }),
    );
    desk.getSourceAnalyses.mockResolvedValue(ResultExtensions.ok([theirs, second]));
    await press(wrapper, 'Save reviewed text');
    expect(desk.reviewSourceAnalysis).toHaveBeenCalledTimes(1);
    expect(reviewText(wrapper)).toBe('Theirs');
    const told = vi.mocked(feedbackBus.notify).mock.calls.map(([notice]) => notice.description);
    expect(told.at(-1)).toContain('Someone else saved this text.');
  });
});

describe('saved analyses read', () => {
  it('says a failed read is unavailable and reads again on Retry', async () => {
    const desk = productsDesk();
    desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.fail(ApiFailureFactory.create('transport')));
    const { wrapper } = await openPage('/products', desk);
    await press(wrapper, 'Analyse image');
    expect(wrapper.text()).toContain('Saved analyses are not available right now');
    expect(wrapper.text()).not.toContain('No saved analysis yet');

    await press(wrapper, 'Retry');
    expect(wrapper.text()).toContain('No saved analysis yet');
    expect(wrapper.text()).not.toContain('not available');
  });

  it('shows the reason the API gives for a record', async () => {
    const desk = productsDesk();
    const failed = analysis('broken', {
      status: 'failed',
      suggestedText: null,
      message: 'Analysis produced no usable suggestions.',
    });
    desk.getSourceAnalyses.mockResolvedValueOnce(ResultExtensions.ok([failed]));
    const { wrapper } = await openPage('/products', desk);
    await press(wrapper, 'Analyse image');
    expect(wrapper.text()).toContain('Analysis produced no usable suggestions.');
  });
});
