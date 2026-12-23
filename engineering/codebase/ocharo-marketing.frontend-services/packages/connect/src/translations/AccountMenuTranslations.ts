import type { UiTranslation } from './UiTranslations';

/** The SDK account menu's texts in Desk's wording; `{name}` stays for the SDK to fill. */
export const AccountMenuTranslations: Readonly<Record<string, Required<UiTranslation>>> = {
  'AccountMenu.menuLabel': { en: 'Account', uz: 'Hisob', ru: 'Учётная запись' },
  'AccountMenu.triggerLabel': {
    en: 'Account menu for {name}',
    uz: '{name} hisob menyusi',
    ru: 'Меню учётной записи {name}',
  },
  'AccountMenu.anonymousTriggerLabel': {
    en: 'Account menu',
    uz: 'Hisob menyusi',
    ru: 'Меню учётной записи',
  },
  'AccountMenu.appearanceLabel': {
    en: 'Appearance',
    uz: 'Ko‘rinish',
    ru: 'Оформление',
  },
  'AccountMenu.systemModeLabel': { en: 'System', uz: 'Tizim', ru: 'Системная' },
  'AccountMenu.lightModeLabel': { en: 'Light', uz: 'Yorug‘', ru: 'Светлая' },
  'AccountMenu.darkModeLabel': { en: 'Dark', uz: 'Qorong‘i', ru: 'Тёмная' },
  'AccountMenu.languageLabel': { en: 'Language', uz: 'Til', ru: 'Язык' },
  'AccountMenu.organizationLabel': {
    en: 'Organization',
    uz: 'Tashkilot',
    ru: 'Организация',
  },
  'AccountMenu.versionsLabel': {
    en: 'Versions',
    uz: 'Versiyalar',
    ru: 'Версии',
  },
  'AccountMenu.signOutLabel': { en: 'Sign out', uz: 'Chiqish', ru: 'Выйти' },
};
