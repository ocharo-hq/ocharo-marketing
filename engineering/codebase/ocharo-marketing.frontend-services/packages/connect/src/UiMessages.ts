/** @internal A `{name}` placeholder. */
const PlaceholderRegex = /\{(\w+)\}/g;

/** @internal The English text of a key that is not its own text, as Desk keys a word with two readings. */
const KeyedMessages: Readonly<Record<string, string>> = {
  'Apps menu: Blog stories': 'Blog stories',
  'Apps menu: Editorial': 'Editorial',
};

/** @internal The English source of each Uzbek text a page or a stored notice still carries. */
const LegacySources: Readonly<Record<string, string>> = {
  'Qo‘lda joylash; tasdiqlangan avtomatik ulanish mavjud emas': 'Manual publishing; no verified automatic connection',
  'Ocharo tahririy ilovasi; ijtimoiy tarmoq yuborishidan alohida':
    'Ocharo editorial app; separate from social delivery',
  '1 dona': 'Single item',
  'Atlas yuklab olindi.': 'Atlas downloaded.',
  Bajarilgan: 'Completed',
  Bajarilmoqda: 'Running',
  Barchasi: 'All',
  'Bekor qilingan': 'Cancelled',
  Buyurtmalar: 'Orders',
  Detallar: 'Details',
  'Haqiqiy mato va ish yaqin fotosi.': 'Close-up of the actual fabric and craftsmanship.',
  'Havola bosishlar': 'Link clicks',
  'Ikki haqiqiy rang yoki dizayn varianti.': 'Two actual colour or design variants.',
  Joylangan: 'Published',
  'Kanal qabul qilgan': 'Accepted by channel',
  Katalog: 'Catalogue',
  'Kiyilgan ko‘rinish': 'Worn look',
  'Ko‘rib chiqishga tayyor': 'Ready for review',
  'Ko‘rish': 'View',
  Kuzatilgan: 'Observed',
  "Ma'lumot yo'q": 'Unavailable',
  'Mahsulot faktlari': 'Product facts',
  'Mahsulot va sarlavhani kiriting.': 'Enter a product and title.',
  'Mahsulotning old ko‘rinishi iliq och fonda.': 'Product front view on a warm light background.',
  'Matn tekshirilgan': 'Text reviewed',
  'Mato + mahsulot': 'Fabric + product',
  'Mos mato': 'Matching fabric',
  'Mos mato fotosi': 'Matching fabric photo',
  'Mos mato fotosi o‘ng yarmida, mahsulot uning ustida.':
    'Matching fabric on the right half, with the product over it.',
  'Narx kiritilmagan': 'Price not set',
  "Natija noma'lum": 'Outcome unknown',
  Navbatda: 'Queued',
  'O‘lcham, mato va xarid ma’lumotlari.': 'Size, fabric and purchase details.',
  'O‘qish': 'Read',
  'Ocharo Katalog': 'Ocharo Catalogue',
  'Post rejaga qo‘shildi.': 'Post added to the plan.',
  'Post saqlandi.': 'Post saved.',
  'Post to‘plami yuklab olindi.': 'Post package downloaded.',
  'Qayta tekshirish kerak': 'Needs rechecking',
  'Qisman olingan': 'Partial',
  'Qo‘lda kuzatuv saqlandi. Kanal tasdig‘i o‘zgarmadi.': 'Manual observation saved. Channel confirmation is unchanged.',
  "Qo'llanmaydi": 'Unsupported',
  'Qora fon': 'Dark background',
  Qoralama: 'Draft',
  Qoralamalar: 'Drafts',
  Rejada: 'Planned',
  'Ruxsat bekor qilingan': 'Authorization revoked',
  'Sahifa topilmadi': 'Page not found',
  'Sana tekshirilishi kerak': 'Date needs checking',
  'Sana va vaqt': 'Date and time',
  'Sana va vaqtni tanlang': 'Choose a date and time',
  'Sana va vaqtni tanlang.': 'Choose a date and time.',
  'Sana va vaqtni tekshiring.': 'Check the date and time.',
  'Sana va vaqtni to‘ldiring.': 'Fill in the date and time.',
  'Saqlangan post': 'Saved post',
  'Shu post varianti tekshirildi.': 'This post variant was reviewed.',
  'So‘rovlar': 'Enquiries',
  Sozlangan: 'Configured',
  Tasdiqlangan: 'Confirmed',
  'Tasdiqlangan ulanish orqali yuborish yoki qo‘lda eksport': 'Send through a verified connection or export manually',
  'Tasvir tayyorlash': 'Image preparation',
  'Tasvir tayyorlash navbatga qo‘shildi.': 'Image preparation queued.',
  'Tasvirni tayyorlab, postga qo‘shing.': 'Prepare the image and add it to the post.',
  Tayyor: 'Ready',
  'Tayyor karta': 'Prepared card',
  'Tayyor tasvir postga qo‘shildi.': 'Prepared image added to the post.',
  Tekshirilgan: 'Verified',
  Tekshirilmagan: 'Unverified',
  'Tekshirish kerak': 'Needs review',
  'Tekshiruv o‘tmadi': 'Verification failed',
  Tillar: 'Languages',
  'To‘liq kiyilgan foto va qisqa sarlavha.': 'Full outfit photo and a short heading.',
  'To‘xtatilgan': 'Held',
  Ulanmagan: 'Disconnected',
  Xato: 'Failed',
  'Xuddi shu kompozitsiya to‘q fonda.': 'The same composition on a dark background.',
  'Yangi o‘zgarishlar saqlanmagan. Avval ularni saqlang.': 'New changes are unsaved. Save them first.',
  'Yorug‘ fon': 'Light background',
  objectId: 'Object ID',
  collection: 'Collection',
  place: 'Place',
  period: 'Period',
  materials: 'Materials',
  technique: 'Technique',
  dimensions: 'Dimensions',
  maker: 'Maker',
  attributionNote: 'Attribution note',
  kind: 'Kind',
  credit: 'Credit',
  rights: 'Rights',
  sourceUrl: 'Source URL',
  region: 'Region',
  fabric: 'Fabric',
  front: 'Front',
  detail: 'Detail',
  reference: 'Reference',
  generated: 'Generated',
  hero: 'Hero',
  draft: 'Draft',
  published: 'Published',
  scheduled: 'Scheduled',
  archived: 'Archived',
  planned: 'Planned',
  accepted: 'Accepted by channel',
  queued: 'Queued',
  running: 'Running',
  completed: 'Completed',
  failed: 'Failed',
  unknown: 'Outcome unknown',
  cancelled: 'Cancelled',
  new: 'New',
  contacted: 'Contacted',
  qualified: 'Qualified',
  closed: 'Closed',
  confirmed: 'Confirmed',
  cumulative: 'Cumulative',
  post: 'Post',
  account: 'Account',
  places: 'Places',
  techniques: 'Techniques',
  motifs: 'Motifs',
  occasions: 'Occasions',
  textileSlugs: 'Related textiles',
};

/** @internal Stored notices that carry a value: the text they match, its English and the names of its values. */
const LegacyEnvelopes: readonly (readonly [RegExp, string, readonly string[]])[] = [
  [
    /^Imported (\d+) drafts; preserved (\d+) existing items\.$/,
    'Imported {created} drafts; preserved {skipped} existing items.',
    ['created', 'skipped'],
  ],
  [/^“(.*)” bo‘limi saqlandi\.$/, 'Topic “{name}” saved.', ['name']],
  [/^Amal bajarilmadi \((\d+)\)\. Qayta urinib ko'ring\.$/, 'The operation failed ({status}). Try again.', ['status']],
  [/^Xizmat (\d+) xato qaytardi\.$/, 'The service returned error {status}.', ['status']],
  [/^Rejalashtirildi: (.*)\.$/, 'Scheduled: {date}.', ['date']],
  [/^(\d+)-versiya tiklandi\.$/, 'Revision {revision} restored.', ['revision']],
];

/** @internal Reads a table's own text for a key, or the key itself. */
function readOwn(table: Readonly<Record<string, string>>, key: string): string {
  return Object.hasOwn(table, key) ? table[key]! : key;
}

/** Resolves one interface message to English and fills its variables; text without an entry stays as it is. */
export function translateUi(source: string, variables?: Readonly<Record<string, string | number>>): string {
  for (const [pattern, message, names] of LegacyEnvelopes) {
    const match = source.match(pattern);
    if (match)
      return translateUi(message, Object.fromEntries(names.map((name, index) => [name, match[index + 1] ?? ''])));
  }
  const key = readOwn(LegacySources, source);
  return readOwn(KeyedMessages, key).replace(PlaceholderRegex, (match, name: string) =>
    variables && Object.hasOwn(variables, name) ? String(variables[name]) : match,
  );
}
