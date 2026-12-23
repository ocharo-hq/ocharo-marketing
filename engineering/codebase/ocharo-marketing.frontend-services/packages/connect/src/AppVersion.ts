/** The release the build injects. */
declare const __APP_VERSION__: string;

/** The version of a build that is not a release. */
export const DevelopmentVersion = 'dev';

/** The version this tab runs. */
export const AppVersion = typeof __APP_VERSION__ === 'string' ? __APP_VERSION__ : DevelopmentVersion;
