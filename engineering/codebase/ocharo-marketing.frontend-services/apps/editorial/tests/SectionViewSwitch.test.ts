import { mount } from '@vue/test-utils';
import { expect, it } from 'vitest';

import SectionTextEditor from '../src/presentation/blog/components/SectionTextEditor.vue';

it('offers one switch between the text and its preview', () => {
  const section = {
    heading: 'One',
    paragraphs: ['Text'],
    list: null,
    sourceIndexes: null,
    format: 'markdown' as const,
  };
  const wrapper = mount(SectionTextEditor, { props: { section, id: 'one' }, attachTo: document.body });
  const switches = wrapper.findAll('button').filter((option) => option.text().toLowerCase() === 'preview');
  expect(switches).toHaveLength(1);
  wrapper.unmount();
});
