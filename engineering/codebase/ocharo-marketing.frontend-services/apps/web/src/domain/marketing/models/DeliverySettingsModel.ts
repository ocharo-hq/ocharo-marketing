/** Records server evidence used by the operator workflow. */
export interface DeliverySettingsModel {
  publishingEnabled: boolean;
  metricReadsEnabled: boolean;
  accountVerificationEnabled: boolean;
  /** How late a post confirmed unsent may still go out. */
  maximumLatenessMinutes: number;
}
