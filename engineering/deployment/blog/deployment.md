# deployment/

*Last updated: 2026-12-23*

Wheelhouse deploys this image as the `blog` service and public site of `../deploy.yml`, with the published pages public and `/studio/` and `/api/blog/*` behind Ocharo's Identity (BFF client `editorial`). A static copy still comes from Sayt → Statik sayt (ZIP). Details: `../deployment.md` § Wheelhouse.
Rules: wow-two-ws/conventions/development/repo/structure/repo-structure.md

## Local settings

The Editorial API's `https` launch profile (HTTPS 8280) sets `ASPNETCORE_ENVIRONMENT=Development` and
`LOCAL_SETTINGS=true`, so the run reads `OcharoBlog.Api/appsettings.Local.json` through the SDK's `AddSettingsFiles`.
The file is gitignored and excluded from image builds; tests, review scripts and containers never read it.
`appsettings.Development.json` holds deployable defaults only. Machine values belong in the local file:

```json
{
  "Identity": {
    "Client": {
      "Authority": "https://localhost:8404",
      "ClientId": "editorial",
      "ClientSecret": "<the editorial client's secret>",
      "CookieName": "__Host-ocharo-editorial",
      "PostSignOutRedirectPath": "/"
    },
    "Resource": { "Uri": "https://localhost:8280/" }
  },
  "Blog": {
    "OrganizationId": "<Ocharo's organization id in that Identity>",
    "CatalogueBaseUrl": "https://localhost:8278",
    "BrandBaseUrl": "https://localhost:8286",
    "DeskBaseUrl": "https://localhost:8264",
    "SeedAssetRoot": "../../ocharo-marketing.frontend-services/apps/blog/public/assets"
  }
}
```

Startup refuses without the client block, `Identity:Resource:Uri` or `Blog:OrganizationId`, with a key the settings do
not name, with a bad `Blog:BrandSlug` or `Blog:MaximumImageBytes` above 20 MiB, and when `Blog:DeskBaseUrl`,
`Blog:MarketingBaseUrl` or `Blog:CatalogueAdminUrl` is set to anything but an HTTPS address: a token or a visitor's
contact details travel there. A release's migration and rollback steps are in
[the deployment](../deployment.md#release-v0119).

The public pages read the catalogue from `Blog:CatalogueBaseUrl` and the brand kit from `Blog:BrandBaseUrl`;
`Blog:PlatformBaseUrl`, when set, reads both from Desk's feed instead. Without `Blog:MarketingBaseUrl`, the enquiry form
answers 503, and without `Blog:DeskBaseUrl`, background removal reads unavailable. Without `Blog:SeedAssetRoot`, a first
seed of an empty database stores the stories without their cover images. The OpenAPI document maps only on a local run.
