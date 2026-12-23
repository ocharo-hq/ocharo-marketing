using OcharoMarketing.Api.Configurations;
using WoD.Sdk.Beta.Be.Meta;

// Answers a verb on the built host (`migrate`, `config check`, `import-sqlite`) and exits, or serves the host.
return await ServiceHost.RunAsync(
    args, builder => builder.Configure(), app => app.ConfigureAsync(), verbs => verbs.AddMarketingVerbs());

public partial class Program;
