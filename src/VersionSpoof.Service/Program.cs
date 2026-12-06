using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Infrastructure.Interop;
using VersionSpoof.Infrastructure.Services;
using VersionSpoof.Service;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "VersionSpoof");
builder.Services.AddSingleton<ILocalizationService>(_ => new JsonLocalizationService());
builder.Services.AddSingleton<ISpoofLauncher, NativeSpoofLauncher>();
builder.Services.AddSingleton<NativeProcessController>();
builder.Services.AddSingleton(services => new SharedPolicyPublisher(
    GlobalProtocolConstants.PolicyMappingName,
    services.GetRequiredService<ILogger<SharedPolicyPublisher>>()));
builder.Services.AddSingleton<WarmInjectorPool>();
builder.Services.AddSingleton<IfeoRegistrationManager>();
builder.Services.AddSingleton<EtwProcessMonitor>();
builder.Services.AddSingleton(services => new PersistedPolicyStore(
    logger: services.GetRequiredService<ILogger<PersistedPolicyStore>>()));
builder.Services.AddSingleton<GlobalEngine>();
builder.Services.AddHostedService(services => services.GetRequiredService<GlobalEngine>());
builder.Services.AddHostedService<ControlServer>();
builder.Services.AddHostedService<ProcessBrokerServer>();
await builder.Build().RunAsync();
