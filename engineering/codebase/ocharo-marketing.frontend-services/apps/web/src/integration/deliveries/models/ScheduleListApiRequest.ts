/** Defines which plans one page of the list holds. */
export interface ScheduleListApiRequest {
  /** The first instant of the wanted time, itself included. */
  readonly from: string;
  /** The instant the wanted time ends before. */
  readonly to: string;
  readonly pageNumber: number;
  readonly pageSize: number;
}
