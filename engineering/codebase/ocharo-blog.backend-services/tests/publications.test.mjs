// Runs the public apps' own script over a small stand-in for the browser: `node --test tests/publications.test.mjs`.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import vm from 'node:vm';

const script = await readFile(
  new URL('../OcharoBlog.Application/Blog/Site/Theme/publications.js', import.meta.url), 'utf8');

const settle = () => new Promise(resolve => setImmediate(resolve));

/** Builds a form whose fields are plain objects and whose listeners the test calls. */
function createForm(action, fields) {
  const listeners = {};
  const form = {
    action, fields, status: { textContent: '' }, button: { disabled: false }, resets: 0,
    addEventListener: (name, listener) => { listeners[name] = listener; },
    reportValidity: () => true,
    reset: () => { form.resets++; },
    querySelector: selector => selector === '[type=submit]' ? form.button
      : selector === '[data-inquiry-status]' ? form.status
        : fields.find(field => selector === `[name=${field.name}]`),
    querySelectorAll: () => fields,
    raise: async name => {
      const event = { prevented: false, preventDefault() { event.prevented = true; } };
      await listeners[name](event);
      return event;
    },
  };
  return form;
}

/** Runs the script on a page and returns what the page asked the browser for. */
function open({ path = '/', filter = null, enquiry = null, answer = null, cards = [] }) {
  const asked = [];
  const history = [];
  const found = selector => ({ '[data-filter-form]': filter })[selector] ?? null;
  const all = selector => ({
    '[data-inquiry]': enquiry ? [enquiry] : [],
    '[data-filter-grid] [data-item]': cards,
  })[selector] ?? [];
  const location = new URL(path, 'https://ocharo.test');
  class FormData {
    constructor(form) { this.form = form; }
    * [Symbol.iterator]() {
      for (const field of this.form.fields) if (field.checked !== false) yield [field.name, field.value];
    }
  }
  vm.runInNewContext(script, {
    document: { querySelector: found, querySelectorAll: all },
    window: { history: { replaceState: (_state, _title, address) => history.push(address) }, addEventListener() {} },
    location, FormData, URL, URLSearchParams, crypto, setTimeout,
    fetch: async (address, request) => { asked.push({ address, ...request }); return answer(); },
  });
  return { asked, history };
}

const enquiryForm = () => createForm('https://ocharo.test/api/public/inquiries', [
  { name: 'submissionId', value: 'first-id' }, { name: 'productId', value: 'jacket' },
  { name: 'sourcePath', value: '/catalogue/pieces/jacket/' }, { name: 'name', value: 'Nodira' },
  { name: 'message', value: 'Is it available?' }, { name: 'consent', value: 'true', checked: true },
  { name: 'website', value: '' },
]);
const json = (status, body) => () => ({ ok: status < 300, status, json: async () => body });

async function send(answer) {
  const enquiry = enquiryForm();
  const page = open({ path: '/pieces/jacket/', enquiry, answer });
  const event = await enquiry.raise('submit');
  await settle();
  return { ...page, enquiry, event, status: enquiry.status.textContent, id: enquiry.fields[0].value };
}

test('an enquiry sends its form to the form\'s own address and shows the reference', async () => {
  const sent = await send(json(200, { reference: 'abc' }));

  assert.equal(sent.event.prevented, true);
  assert.equal(sent.asked[0].address, 'https://ocharo.test/api/public/inquiries');
  assert.deepEqual(JSON.parse(sent.asked[0].body), {
    submissionId: 'first-id', productId: 'jacket', sourcePath: '/catalogue/pieces/jacket/', name: 'Nodira',
    message: 'Is it available?', consent: true, website: '',
  });
  assert.equal(sent.status, 'Your enquiry is saved. Reference abc. No order or payment was placed.');
  assert.equal(sent.enquiry.resets, 1);
  assert.notEqual(sent.id, 'first-id');
  assert.equal(sent.enquiry.button.disabled, false);
});

for (const [name, answer] of [
  ['an answer that is no JSON', () => ({ ok: false, status: 404, json: async () => JSON.parse('<!doctype html>') })],
  ['a dropped connection', () => { throw new TypeError('Failed to fetch'); }],
  ['a refusal without a reason', json(502, {})],
  ['a success that is no JSON', () => ({ ok: true, status: 200, json: async () => JSON.parse('<!doctype html>') })],
  ['a success without a reference', json(200, { status: 'ok' })],
]) test(`${name} shows a sentence of ours`, async () => {
  const sent = await send(answer);

  assert.match(sent.status, /^We could not confirm delivery\. Your message stays here/);
  assert.equal(sent.enquiry.resets, 0);
  assert.equal(sent.enquiry.button.disabled, false);
});

test('an answer without a reference keeps the id, so a repeat is recognised', async () => {
  assert.equal((await send(json(200, {}))).id, 'first-id');
});

test('an enquiry that may be saved keeps its id, a refused one gets another', async () => {
  const unconfirmed = await send(json(503, { detail: 'We could not confirm delivery.' }));
  const limited = await send(json(429, { detail: 'Too many enquiries.' }));
  const refused = await send(json(400, { detail: 'Enter a valid email address.' }));

  assert.equal(unconfirmed.id, 'first-id');
  assert.equal(limited.id, 'first-id');
  assert.equal(refused.status, 'Enter a valid email address.');
  assert.notEqual(refused.id, 'first-id');
});

const filterForm = () => createForm('https://ocharo.test/atlas/gallery/', [
  { name: 'q', value: '' }, { name: 'places', value: '' }, { name: 'motifs', value: '' },
]);
const card = (places, motifs) => ({ dataset: { places, motifs, search: '' }, hidden: false });

test('a filter on a tag page keeps the tag and moves the address to the whole list', async () => {
  const filter = filterForm();
  const cards = [card('bukhara', 'pomegranate'), card('bukhara', 'almond'), card('nurata', 'pomegranate')];
  const page = open({ path: '/atlas/places/bukhara/', filter, cards });
  assert.deepEqual(cards.map(item => item.hidden), [false, false, true]);

  filter.fields[2].value = 'pomegranate';
  await filter.raise('change');

  assert.deepEqual(cards.map(item => item.hidden), [false, true, true]);
  assert.equal(page.history.at(-1), '/atlas/gallery/?places=bukhara&motifs=pomegranate');
});

test('a filter on the list keeps the list\'s address, and a reset clears choices the page arrived with', async () => {
  const filter = filterForm();
  const page = open({ path: '/atlas/gallery/?places=bukhara', filter, cards: [card('nurata', '')] });
  assert.equal(filter.fields[1].value, 'bukhara');

  const event = await filter.raise('reset');

  assert.equal(event.prevented, true);
  assert.equal(filter.fields[1].value, '');
  assert.equal(page.history.at(-1), '/atlas/gallery/');
});
