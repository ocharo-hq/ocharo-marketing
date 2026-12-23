import type { ProductModel } from './models/ProductModel';
import type { WorkspaceModel } from './models/WorkspaceModel';

/** @internal The labels of the recorded workflow states. */
const StatusLabels: Record<string, string> = {
  draft: 'Draft',
  approved: 'Reviewed',
  planned: 'Planned',
  queued: 'Queued',
  running: 'Running',
  completed: 'Ready',
  published: 'Published',
  failed: 'Failed',
  unknown: 'Outcome unknown',
  cancelled: 'Cancelled',
  'not-configured': 'Disconnected',
  configured: 'Configured',
  unsupported: 'Unsupported',
  unavailable: 'Unavailable',
  'not-connected': 'Disconnected',
  'not-supported': 'Unsupported',
  not_supported: 'Unsupported',
  pending: 'Needs review',
  TBD: 'Needs review',
  confirmed: 'Confirmed',
  verified: 'Verified',
  stale: 'Needs rechecking',
  'verification-failed': 'Verification failed',
  partial: 'Partial',
  'not-verified': 'Unverified',
  held: 'Held',
  revoked: 'Authorization revoked',
  accepted: 'Accepted by channel',
  ready: 'Ready for review',
  reviewed: 'Text reviewed',
  observed: 'Observed',
  succeeded: 'Completed',
};
/** @internal The names of the image types, by role. */
const AssetRoleLabels: Readonly<Record<string, string>> = {
  front: 'Product front view',
  detail: 'Product detail',
  reference: 'Original photo',
  fabric: 'Matching fabric',
  generated: 'Generated image',
  card: 'Post card',
};
/** @internal The names of the card presets, by id. */
const PresetNames: Readonly<Record<string, string>> = {
  't02-bone': 'Light background',
  't02-charcoal': 'Dark background',
  't01-fabric-right': 'Fabric + product',
};
/** @internal What each card preset shows, by id. */
const PresetDescriptions: Readonly<Record<string, string>> = {
  't02-bone': 'Product front view on a warm light background.',
  't02-charcoal': 'The same composition on a dark background.',
  't01-fabric-right': 'Matching fabric on the right half, with the product over it.',
};
/** @internal Writes numbers as the interface does. */
const InterfaceNumbers = new Intl.NumberFormat('en-GB');
/** @internal Writes numbers as an Uzbek caption does. */
const CaptionNumbers = new Intl.NumberFormat('uz-UZ');

/** Provides total presentation operations over marketing data. */
export const MarketingExtensions = {
  statusLabel(value: string): string {
    return StatusLabels[value] ?? value;
  },
  assetRoleLabel(role: string): string {
    return AssetRoleLabels[role] ?? role;
  },
  presetName(id: string, fallback: string): string {
    return PresetNames[id] ?? fallback;
  },
  presetDescription(id: string, fallback: string): string {
    return PresetDescriptions[id] ?? fallback;
  },
  productAsset(workspace: WorkspaceModel | null, product: ProductModel | undefined): string | null {
    if (!workspace || !product) return null;
    return workspace.assets.find((asset) => asset.id === product.heroAssetId)?.url ?? null;
  },
  /** Lists the products the catalogue still lists. */
  listedProducts(workspace: WorkspaceModel | null): ProductModel[] {
    return workspace?.products.filter((item) => !item.withdrawnAt) ?? [];
  },
  formatPrice(value: number | null, currency: string): string {
    return value === null ? 'Price not set' : `${InterfaceNumbers.format(value)} ${currency}`;
  },
  /** Builds an Uzbek caption from the product's recorded facts alone. */
  buildCaption(product: ProductModel): string {
    const lines = [product.name];
    if (product.material) lines.push(`Mato: ${product.material}`);
    if (product.sizes.length) lines.push(`O'lchamlar: ${product.sizes.join(', ')}`);
    if (product.price !== null) lines.push(`1 dona: ${CaptionNumbers.format(product.price)} ${product.currency}`);
    return lines.join('\n');
  },
} as const;
