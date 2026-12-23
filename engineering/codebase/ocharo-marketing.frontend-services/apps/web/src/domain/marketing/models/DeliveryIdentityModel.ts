/** Records server evidence used by the operator workflow. */
export interface DeliveryIdentityModel {
  connectionId: string;
  provider: string;
  revision: number;
  accountId: string;
  destinationId: string;
  displayName: string;
  /** The destination's public name without an at sign; `null` for a private channel. */
  username: string | null;
  capabilities: string[];
  verifiedAt: string;
}
