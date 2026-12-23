/** The languages a post is written in; each names itself. */
export const LocaleOptions = [
  { value: 'uz', label: 'O‘zbekcha' },
  { value: 'ru', label: 'Русский' },
  { value: 'en', label: 'English' },
] as const;

/** The placeholders a caption template can carry; a line whose value is empty is left out. */
export const TemplatePlaceholders =
  '{name} {fabric} {decoration} {description} {sizes} {available} {price} {wholesale} {brand} {id}';
