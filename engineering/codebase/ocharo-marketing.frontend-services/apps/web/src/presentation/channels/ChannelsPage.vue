<script setup lang="ts">
import { onMounted } from 'vue';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion } from '@wod-sdk-beta/fe/presentation/feedback';
import { CheckboxInput, TextAreaInput, TextInput, UrlInput } from '@wod-sdk-beta/fe/presentation/forms';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useChannelPlan } from '../../application/automation';
import { useMarketingWorkspace } from '../../application/common';
import type { ChannelStrategyModel } from '../../domain/marketing';
import { OperationsExtensions as ops } from '../../domain/marketing/OperationsExtensions';

/** @internal The free-text fields of a plan, in the order they are filled. */
const TextFields = [
  { key: 'purpose', label: 'Purpose' },
  { key: 'audience', label: 'Audience' },
  { key: 'pillars', label: 'Themes and content directions' },
  { key: 'formats', label: 'Formats' },
] as const;
/** @internal The name of each field another save can change. */
const FieldLabels: Readonly<Partial<Record<string, string>>> = {
  active: 'active in the plan',
  purpose: 'purpose',
  audience: 'audience',
  pillars: 'themes',
  formats: 'formats',
  owner: 'owner',
  profileUrl: 'channel URL',
  weeklyTarget: 'posts per week',
  reviewEveryDays: 'results check interval',
} satisfies Partial<Record<keyof ChannelStrategyModel, string>>;

/** Renders every channel's plan beside what really happened on it this week. */
defineOptions({ name: 'ChannelsPage' });
const { t: ui, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const { editRefusal } = useRights();
const {
  overview,
  isLoading,
  failure,
  load,
  form: editing,
  isDirty,
  isSaving,
  conflict,
  conflictFields,
  overlaps,
  edit,
  close,
  save,
  keepMine,
  takeTheirs,
} = useChannelPlan();
/** Names the fields of a plan an operator knows by a word. */
const named = (fields: readonly string[]) => fields.flatMap((field) => FieldLabels[field] ?? []);
onMounted(load);
</script>

<template>
  <div class="space-y-6">
    <header class="flex flex-wrap items-start justify-between gap-4">
      <div>
        <p class="text-xs uppercase tracking-widest text-primary">{{ ui('Channel map') }}</p>
        <h1 class="mt-2 font-editorial text-3xl">{{ ui('Each channel’s purpose') }}</h1>
        <p class="mt-3 max-w-2xl text-sm leading-6 text-muted-foreground">
          {{
            ui(
              'Set the audience, topics, owner and weekly target. Plans, actual deliveries and manual posts are counted separately.',
            )
          }}
        </p>
      </div>
      <Button variant="outline" class="min-h-11" @click="desk.navigate('/automation')">{{
        ui('Publishing schedule')
      }}</Button>
    </header>
    <p v-if="overview" class="text-xs text-muted-foreground">
      {{ ui('Week:') }} {{ formatDate(overview.weekStartsAt) }} – {{ formatDate(overview.weekEndsAt) }} ·
      {{ overview.timeZone }} {{ ui('· End date is excluded.') }}
    </p>
    <p class="text-xs leading-6 text-muted-foreground">
      {{
        ui(
          'Confirmed this week counts when channel confirmation arrived; older posts may be confirmed later. Manual posts use their publication date. An unlinked manual record may describe the same post; the two columns are not added together.',
        )
      }}
    </p>
    <div class="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_minmax(300px,420px)]">
      <DataRegion
        :is-first-load="overview === null && failure === null"
        :is-refreshing="isLoading && overview !== null"
        :error="failure === null ? null : { message: failure }"
        :has-data="overview !== null"
        :is-empty="overview?.channels.length === 0"
        :empty-title="ui('No channels yet.')"
        :unavailable-title="ui('Channel plans are unavailable right now.')"
        :loading-label="ui('Loading channel plans…')"
        @retry="load"
      >
        <template #retry="{ retry }">
          <Button variant="outline" class="min-h-11" @click="retry">{{ ui('Retry') }}</Button>
        </template>
        <template #skeleton>
          <div class="grid gap-4 sm:grid-cols-2" aria-hidden="true">
            <div v-for="card in 4" :key="card" class="h-64 animate-pulse rounded-2xl bg-muted" />
          </div>
        </template>
        <div class="grid gap-4 sm:grid-cols-2">
          <article
            v-for="item in overview?.channels"
            :key="item.strategy.channel"
            class="min-w-0 rounded-2xl border border-border bg-card p-5"
          >
            <div class="flex flex-wrap items-center justify-between gap-3">
              <h2 class="font-editorial text-2xl">
                {{ ops.channels[item.strategy.channel] ?? item.strategy.channel }}
              </h2>
              <span class="rounded-full bg-muted px-2 py-1 text-xs">{{
                item.strategy.active ? ui('Active in plan') : ui('No plan set')
              }}</span>
            </div>
            <p class="mt-3 text-sm">{{ item.strategy.purpose || ui('Set its purpose') }}</p>
            <dl class="mt-4 space-y-2 text-xs leading-5">
              <div>
                <dt class="text-muted-foreground">{{ ui('Audience') }}</dt>
                <dd>{{ item.strategy.audience || '—' }}</dd>
              </div>
              <div>
                <dt class="text-muted-foreground">{{ ui('Themes') }}</dt>
                <dd>{{ item.strategy.pillars || '—' }}</dd>
              </div>
              <div>
                <dt class="text-muted-foreground">{{ ui('Formats · owner') }}</dt>
                <dd>{{ item.strategy.formats || '—' }} · {{ item.strategy.owner || '—' }}</dd>
              </div>
            </dl>
            <a
              v-if="item.strategy.profileUrl"
              :href="item.strategy.profileUrl"
              target="_blank"
              rel="noopener noreferrer"
              class="block break-all py-3.5 text-xs text-primary"
              >{{ item.strategy.profileUrl }}</a
            >
            <p class="mt-3 text-[11px] leading-5 text-muted-foreground">
              {{ ui(ops.deliveryMode(item.strategy.channel)) }}
            </p>
            <div class="mt-4 grid grid-cols-2 gap-2 text-xs">
              <div class="rounded-lg bg-muted p-3">
                {{ ui('Weekly target')
                }}<strong class="mt-1 block text-lg">{{ item.strategy.weeklyTarget || '—' }}</strong>
              </div>
              <div class="rounded-lg bg-muted p-3">
                {{ ui('Weekly slots') }}<strong class="mt-1 block text-lg">{{ item.weeklySlots }}</strong>
              </div>
              <div class="rounded-lg bg-muted p-3">
                {{ ui('Confirmed this week')
                }}<strong class="mt-1 block text-lg">{{ item.confirmedReceiptsThisWeek }}</strong>
              </div>
              <div class="rounded-lg bg-muted p-3">
                {{ ui('Manually recorded') }}<strong class="mt-1 block text-lg">{{ item.manualPostsThisWeek }}</strong>
              </div>
            </div>
            <p class="mt-3 text-xs text-muted-foreground">
              {{
                ui('Next 7 days: {count} plans. Results: {observed}.', {
                  count: item.upcomingPlans,
                  observed: item.lastObservationAt ? formatDate(item.lastObservationAt) : ui('no observation'),
                })
              }}
            </p>
            <ul v-if="item.warnings.length" class="mt-3 space-y-1 text-xs leading-5 text-warning">
              <li v-for="warning in item.warnings" :key="warning">{{ ui(warning) }}</li>
            </ul>
            <RightsButton
              needs="edit"
              class="mt-4 min-h-11"
              size="sm"
              variant="outline"
              :is-disabled="isDirty || isSaving"
              @click="edit(item.strategy)"
              >{{ ui('Edit plan') }}</RightsButton
            >
          </article>
        </div>
      </DataRegion>
      <form
        v-if="editing"
        class="order-first space-y-4 rounded-2xl border border-border bg-card p-5 xl:sticky xl:top-6 xl:order-last"
        @submit.prevent="save"
      >
        <h2 class="font-editorial text-2xl">
          {{ ui('{channel} plan', { channel: ops.channels[editing.channel] ?? editing.channel }) }}
        </h2>
        <SaveConflictAlert
          v-if="conflict"
          title="Someone else saved this channel’s plan"
          :changed="named(conflictFields)"
          :overlaps="named(overlaps)"
          :keep-refusal="editRefusal"
          :is-busy="isSaving"
          @keep="keepMine"
          @take="takeTheirs"
        />
        <fieldset :disabled="isSaving || editRefusal !== null" class="space-y-4">
          <label class="flex min-h-11 items-center gap-2 text-sm"
            ><CheckboxInput v-model="editing.active" />{{ ui('Mark channel active in the plan') }}</label
          >
          <label v-for="field in TextFields" :key="field.key" class="block text-xs font-semibold"
            >{{ ui(field.label) }}<TextAreaInput v-model="editing[field.key]" :rows="2" :maxlength="500" class="mt-1" />
          </label>
          <label class="block text-xs font-semibold"
            >{{ ui('Owner') }}<TextInput v-model="editing.owner" :maxlength="120" class="mt-1"
          /></label>
          <label class="block text-xs font-semibold"
            >{{ ui('Channel or page URL')
            }}<UrlInput
              v-model="editing.profileUrl"
              pattern="https://.*"
              placeholder="https://"
              :maxlength="500"
              class="mt-1"
          /></label>
          <div class="grid grid-cols-2 gap-3">
            <label class="block text-xs font-semibold"
              >{{ ui('Posts per week')
              }}<input
                v-model.number="editing.weeklyTarget"
                type="number"
                inputmode="numeric"
                min="0"
                max="100"
                required
                class="mt-1 min-h-11 w-full rounded-lg border border-border bg-background p-2 text-sm"
            /></label>
            <label class="block text-xs font-semibold"
              >{{ ui('Results check interval (days)')
              }}<input
                v-model.number="editing.reviewEveryDays"
                type="number"
                inputmode="numeric"
                min="1"
                max="90"
                required
                class="mt-1 min-h-11 w-full rounded-lg border border-border bg-background p-2 text-sm"
            /></label>
          </div>
        </fieldset>
        <p class="text-xs leading-5 text-muted-foreground">
          {{ ui('This target does not create a schedule. Set times in Automation.') }}
        </p>
        <div class="flex flex-wrap gap-3">
          <RightsButton
            needs="edit"
            type="submit"
            class="min-h-11"
            :is-disabled="isSaving || !isDirty || conflict !== null"
            :is-loading="isSaving"
            >{{ ui('Save plan') }}</RightsButton
          ><Button type="button" variant="ghost" class="min-h-11" :is-disabled="isSaving" @click="close">{{
            isDirty ? ui('Close without saving') : ui('Close')
          }}</Button>
        </div>
        <p v-if="isDirty" class="text-xs text-warning">{{ ui('Unsaved changes') }}</p>
      </form>
      <section
        v-else-if="overview"
        class="rounded-2xl border border-dashed border-border p-6 text-sm leading-7 text-muted-foreground"
      >
        {{ ui('Open editing from a channel card. The initial state does not connect a channel or send posts.') }}
      </section>
    </div>
    <UnsavedChangesGuard :is-dirty="isDirty || isSaving" />
  </div>
</template>
