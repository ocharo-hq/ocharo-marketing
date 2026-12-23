import { ref, toRaw } from 'vue';
import { EditExtensions, type MergePlan } from '@ocharomarketing/connect/EditExtensions';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';

import type { AutomationSettingsModel } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';

/** @internal How the settings' lists relate: a slot is known by its id, a day and a channel by itself. */
const SettingsPlan: MergePlan = { lists: { slots: { id: 'id' }, days: 'value', defaultChannels: 'value' } };

/** @internal Reads a number field an operator cleared as zero, which turns the pass off. */
function toWholeNumber(value: number): number {
  return Math.trunc(Number(value) || 0);
}

/** Manages the automation settings: one form, one save, one version. */
export function useAutomationSettings() {
  const desk = useMarketingWorkspace();
  const isLoading = ref(false);
  /** Why the settings could not be read, `null` while they are fine. */
  const failure = ref<string | null>(null);
  const versioned = useVersionedForm<AutomationSettingsModel, AutomationSettingsModel>({
    toForm: (settings) => settings,
    merge: (base, mine, theirs) => EditExtensions.mergeFields(base, mine, theirs, SettingsPlan),
    read: () => desk.getAutomation(),
    save: (settings) =>
      desk.saveAutomation({
        ...settings,
        autoSyncHours: toWholeNumber(settings.autoSyncHours),
        autoFillDays: toWholeNumber(settings.autoFillDays),
      }),
    // The desk reports every other refusal itself.
    onRefused(refusal) {
      if (refusal.status === 409) desk.error.value = desk.failureMessage(refusal);
    },
  });

  /** Reads the settings; it never touches edits already on screen. */
  async function load(): Promise<void> {
    if (isLoading.value || versioned.form.value) return;
    isLoading.value = true;
    failure.value = null;
    const result = await desk.getAutomation();
    isLoading.value = false;
    failure.value = result.ok ? null : desk.failureMessage(result.failure);
    if (result.ok) versioned.adopt(result.value);
    else if (failure.value) desk.error.value = failure.value;
  }

  /** Saves the whole form and reports it. */
  async function save(): Promise<void> {
    if (await versioned.submit()) desk.notice.value = 'Automation settings saved.';
  }

  /** Saves the edits over the version saved elsewhere and reports it. */
  async function keepMine(): Promise<void> {
    if (await versioned.keepMine()) desk.notice.value = 'Automation settings saved.';
  }

  /** Writes one language's caption template; an empty one returns to the standard text. */
  function setTemplate(locale: string, text: string): void {
    const form = versioned.form.value;
    if (!form) return;
    const templates = { ...toRaw(form.captionTemplates) };
    if (text.trim()) templates[locale] = text;
    else delete templates[locale];
    form.captionTemplates = templates;
  }

  return { ...versioned, isLoading, failure, load, save, keepMine, setTemplate };
}
