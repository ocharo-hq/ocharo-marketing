<script setup lang="ts">
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import { computed, shallowRef } from 'vue';
import { ArrowRight, CalendarClock, CalendarDays, Check, ImagePlus, Plus, Sparkles } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';

import { useMarketingWorkspace } from '../../../application/common';
import { useUpcomingPlans } from '../../../application/deliveries';
import { PostFilterType } from '../../../application/posts';
import { AssetPictureExtensions } from '../../../application/products';
import {
  ChannelTypeLabels,
  LocaleTypeLabels,
  MarketingExtensions,
  type ChannelType,
  type LocaleType,
  type ProductModel,
  type ScheduleModel,
} from '../../../domain/marketing';
import PlanQueueAction from '../../delivery/components/PlanQueueAction.vue';
import MovePlanModal from '../../posts/components/MovePlanModal.vue';
import CardPreview from '../CardPreview.vue';
import StatusIndicator from '../StatusIndicator.vue';
const { t: ui, formatDate } = useUiLocale();

/** Presents actual preparation work and the next useful post action. */
defineOptions({ name: 'TodayPage' });
/** @internal The English source of who may change a plan. */
const ApproversOnly = 'Only people with approval access can move a plan.';
/** @internal How many coming plans and products the page shows. */
const ShownCount = 3;
const desk = useMarketingWorkspace();
const workspace = desk.workspace;
/** The latest editable post remains the primary continuation target. */
const recent = computed(
  () => [...(workspace.value?.drafts ?? [])].sort((a, b) => b.updatedAt.localeCompare(a.updatedAt))[0],
);
/** The products a new post can start from. */
const listed = computed(() => MarketingExtensions.listedProducts(workspace.value));
/** The preview uses the current post product or first listed product. */
const product = computed(
  () => workspace.value?.products.find((item) => item.id === recent.value?.productId) ?? listed.value[0],
);
/** The preview keeps front view and the saved preset. */
const composition = computed(() => ({
  productId: product.value?.id ?? '',
  presetId: recent.value?.presetId ?? 't02-bone',
  title: recent.value?.title ?? product.value?.name ?? '',
  subtitle: recent.value?.composition?.subtitle ?? '',
  fabricAssetId: recent.value?.composition?.fabricAssetId ?? undefined,
  scale: recent.value?.composition?.scale ?? 1,
  offsetX: recent.value?.composition?.offsetX ?? 0,
  offsetY: recent.value?.composition?.offsetY ?? 0,
  locale: recent.value?.locale ?? 'uz',
}));
/** The saved exact artwork takes precedence over regenerating a proof. */
const selectedArtwork = computed(() => workspace.value?.assets.find((asset) => asset.id === recent.value?.mediaIds[0]));
/** The counts concern persisted work, not audience response. */
const counts = computed(() => {
  const drafts = workspace.value?.drafts ?? [];
  const schedules = workspace.value?.schedules ?? [];
  const totals = workspace.value?.totals;
  const isDraftsCut = (totals?.drafts ?? 0) > drafts.length;
  const isSchedulesCut = (totals?.schedules ?? 0) > schedules.length;
  return [
    {
      label: 'Draft',
      path: `/posts?status=${PostFilterType.Draft}`,
      value: countOf(drafts, 'draft', isDraftsCut),
      icon: ImagePlus,
    },
    {
      label: 'Reviewed',
      path: `/posts?status=${PostFilterType.Approved}`,
      value: countOf(drafts, 'approved', isDraftsCut),
      icon: Check,
    },
    {
      label: 'Planned',
      path: '/calendar',
      value: countOf(schedules, 'planned', isSchedulesCut),
      icon: CalendarDays,
    },
  ];
});
const { upcoming, isReading, hasFailed, retry } = useUpcomingPlans(ShownCount);
/** The plan whose new time is being chosen. */
const moving = shallowRef<ScheduleModel | null>(null);
/** The plan whose delivery is being authorized, `null` outside that. */
const authorizing = shallowRef<ScheduleModel | null>(null);
/** The plans on screen: the next ones, and the one being authorized wherever a colleague moved it. */
const plans = computed(() => {
  const held = authorizing.value;
  if (!held || upcoming.value.some(({ id }) => id === held.id)) return upcoming.value;
  return [...upcoming.value, workspace.value?.schedules.find(({ id }) => id === held.id) ?? held];
});

/** Keeps a plan listed while its authorization is open. */
function hold(plan: ScheduleModel, isOpen: boolean): void {
  authorizing.value = isOpen ? plan : null;
}

/** Resolves a plan's post title without fabricating a missing record. */
function titleOf(plan: ScheduleModel): string {
  const draft = workspace.value?.drafts.find((item) => item.id === plan.draftId);
  return plan.draftTitle ?? (draft?.revision === plan.draftRevision ? draft.title : ui('Saved post'));
}

/** Counts the records of one status; a list cut to its latest records gives the least number. */
function countOf(records: readonly { readonly status: string }[], status: string, isCut: boolean): string {
  return `${records.filter((item) => item.status === status).length}${isCut ? '+' : ''}`;
}

/** Resolves a product's image address, `null` when its image is missing. */
function picture(item: ProductModel): string | null {
  return MarketingExtensions.productAsset(workspace.value, item);
}

/** Names a channel. */
function channelLabel(channel: string): string {
  return ChannelTypeLabels[channel as ChannelType] ?? channel;
}

/** Names a post language. */
function localeLabel(locale: string): string {
  return LocaleTypeLabels[locale as LocaleType] ?? locale;
}
</script>

<template>
  <div class="space-y-7">
    <div class="flex flex-wrap items-end justify-between gap-4">
      <div>
        <p class="mb-2 text-xs font-semibold uppercase tracking-widest text-primary">Ocharo · Marketing</p>
        <h1 class="font-editorial text-3xl tracking-tight md:text-4xl">{{ ui('Give your post its shape.') }}</h1>
        <p class="mt-3 max-w-xl text-sm leading-relaxed text-muted-foreground">
          {{ ui('Product photos, ready templates and your plans in one place.') }}
        </p>
      </div>
      <RightsButton needs="edit" class="min-h-11 lg:min-h-0" @click="desk.navigate('/posts/new')"
        ><Icon :icon="Plus" :size="17" class="mr-2" />{{ ui('Create post') }}</RightsButton
      >
    </div>

    <section
      class="grid overflow-hidden rounded-2xl border border-border bg-card shadow-paper lg:grid-cols-[1.05fr_1fr]"
    >
      <div class="flex flex-col justify-between p-6 md:p-9">
        <div>
          <span class="rounded-full bg-primary-soft px-3 py-1 text-xs font-semibold text-primary">{{
            recent ? ui('Continue') : ui('First post')
          }}</span>
          <h2 class="mt-7 max-w-sm font-editorial text-3xl leading-tight md:text-4xl">
            {{ recent?.title ?? ui('The product takes centre stage.') }}
          </h2>
          <p class="mt-4 max-w-sm text-sm leading-7 text-muted-foreground">
            {{
              recent
                ? ui('Open your saved post and review its text and appearance.')
                : ui('Choose the front view, apply a template and prepare your post.')
            }}
          </p>
          <div class="mt-6 flex flex-wrap gap-2">
            <span class="rounded-lg bg-muted px-3 py-2 text-xs">{{ ui('Front view') }}</span
            ><span class="rounded-lg bg-muted px-3 py-2 text-xs">{{ ui('4:5 format') }}</span
            ><span class="rounded-lg bg-muted px-3 py-2 text-xs">{{ ui(localeLabel(composition.locale)) }}</span>
          </div>
        </div>
        <div class="mt-9">
          <Button
            variant="outline"
            class="min-h-11 lg:min-h-0"
            @click="desk.navigate(recent ? `/posts/${recent.id}` : `/posts/new?product=${product?.id ?? ''}`)"
            >{{ recent ? ui('Open post') : ui('Start with this product')
            }}<Icon :icon="ArrowRight" :size="16" class="ml-2"
          /></Button>
          <p class="mt-4 text-xs text-muted-foreground">
            {{ ui('Template and text review are part of post creation.') }}
          </p>
        </div>
      </div>
      <div class="flex items-center justify-center border-t border-border bg-muted p-6 lg:border-l lg:border-t-0">
        <div class="w-full max-w-64 rotate-1">
          <img
            v-if="selectedArtwork"
            :src="AssetPictureExtensions.thumbnail(selectedArtwork.url)"
            :alt="ui('Image chosen for {title}', { title: recent?.title ?? '' })"
            class="aspect-[4/5] w-full rounded-xl object-contain"
            @error="AssetPictureExtensions.showOriginal($event, selectedArtwork.url)"
          /><CardPreview v-else :composition="composition" :show-issues="false" />
        </div>
      </div>
    </section>

    <div class="grid gap-4 sm:grid-cols-3">
      <button
        v-for="count in counts"
        :key="count.label"
        type="button"
        class="flex items-center gap-4 rounded-xl border border-border bg-card p-5 text-left transition hover:border-primary"
        @click="desk.navigate(count.path)"
      >
        <span class="flex size-10 items-center justify-center rounded-xl bg-muted text-primary"
          ><Icon :icon="count.icon" :size="19"
        /></span>
        <div>
          <p class="text-2xl font-semibold">{{ count.value }}</p>
          <p class="mt-1 text-xs text-muted-foreground">{{ ui(count.label) }}</p>
        </div>
      </button>
    </div>

    <div class="grid gap-6 xl:grid-cols-[1.5fr_1fr]">
      <section class="rounded-2xl border border-border bg-card p-6">
        <div class="mb-5 flex items-center justify-between">
          <h2 class="font-editorial text-xl">{{ ui('From product to post') }}</h2>
          <button
            type="button"
            class="min-h-11 text-xs font-semibold text-primary lg:min-h-0"
            @click="desk.navigate('/products')"
          >
            {{ ui('All') }} <span aria-hidden="true">→</span>
          </button>
        </div>
        <div class="grid grid-cols-3 gap-3">
          <button
            v-for="item in listed.slice(0, ShownCount)"
            :key="item.id"
            type="button"
            class="group text-left"
            @click="desk.navigate(`/posts/new?product=${item.id}`)"
          >
            <div class="flex aspect-[4/5] items-center justify-center overflow-hidden rounded-xl bg-muted p-3">
              <img
                v-if="picture(item)"
                :src="AssetPictureExtensions.thumbnail(picture(item) ?? '')"
                alt=""
                loading="lazy"
                class="h-full w-full object-contain transition group-hover:scale-105"
                @error="AssetPictureExtensions.showOriginal($event, picture(item) ?? '')"
              />
            </div>
            <p class="mt-3 text-sm font-semibold">{{ item.name }}</p>
            <p class="mt-1 text-xs text-muted-foreground">{{ item.category }}</p>
          </button>
        </div>
      </section>
      <section class="rounded-2xl border border-border bg-card p-6">
        <div class="mb-5 flex items-center justify-between">
          <h2 class="font-editorial text-xl">{{ ui('Upcoming plan') }}</h2>
          <Icon :icon="CalendarDays" :size="18" class="text-muted-foreground" />
        </div>
        <p v-if="hasFailed" class="mb-4 flex flex-wrap items-center gap-2 text-xs text-warning" role="alert">
          {{ ui('Some of the next plans could not be read, so nearer ones may be missing.') }}
          <Button variant="outline" size="sm" class="min-h-11 lg:min-h-0" @click="retry">{{ ui('Retry') }}</Button>
        </p>
        <p v-if="isReading && !plans.length" class="text-xs text-muted-foreground" role="status">
          {{ ui('Reading the next plans…') }}
        </p>
        <div
          v-else-if="!plans.length && !hasFailed"
          class="flex min-h-48 flex-col items-center justify-center rounded-xl border border-dashed border-border p-5 text-center"
        >
          <p class="text-sm font-semibold">{{ ui('Nothing is planned ahead') }}</p>
          <p class="mt-2 text-xs leading-6 text-muted-foreground">
            {{ ui('Add a reviewed post to your plan. On disconnected channels it remains a plan.') }}
          </p>
          <Button variant="ghost" size="sm" class="mt-4" @click="desk.navigate('/calendar')">{{
            ui('Open plan')
          }}</Button>
        </div>
        <div v-else-if="plans.length" class="space-y-4">
          <div v-for="item in plans" :key="item.id" class="border-b border-border pb-4 last:border-b-0">
            <p class="text-xs text-muted-foreground">
              {{ formatDate(item.scheduledAt, { hour: '2-digit', minute: '2-digit' }) }} ·
              {{ channelLabel(item.channel) }}
            </p>
            <p class="my-2 text-sm font-semibold">{{ titleOf(item) }}</p>
            <div class="flex flex-wrap items-center justify-between gap-2">
              <StatusIndicator :status="item.status" />
              <RightsButton
                needs="approve"
                :approvers-only="ApproversOnly"
                variant="ghost"
                size="sm"
                class="min-h-11 lg:min-h-0"
                :aria-label="ui('Move the plan of {title}', { title: item.draftTitle ?? ui('Saved post') })"
                :is-disabled="desk.busy.value !== null"
                @click="moving = item"
                ><Icon :icon="CalendarClock" :size="15" class="mr-1" />{{ ui('Move') }}</RightsButton
              >
            </div>
            <PlanQueueAction :plan="item" :title="titleOf(item)" @reviewing="hold(item, $event)" />
          </div>
        </div>
      </section>
    </div>
    <section class="flex flex-wrap items-center justify-between gap-4 rounded-xl bg-primary-soft px-6 py-5">
      <div class="flex items-center gap-3">
        <Icon :icon="Sparkles" :size="19" class="text-primary" />
        <div>
          <h2 class="text-sm font-semibold">{{ ui('Choose templates together') }}</h2>
          <p class="mt-1 text-xs text-muted-foreground">
            {{ ui('Compare in Atlas; apply the chosen variant in everyday work.') }}
          </p>
        </div>
      </div>
      <Button variant="ghost" size="sm" class="min-h-11 lg:min-h-0" @click="desk.navigate('/atlas')"
        >{{ ui('View Atlas') }} <Icon :icon="ArrowRight" :size="15" class="ml-2"
      /></Button>
    </section>
    <MovePlanModal v-model:plan="moving" />
  </div>
</template>
