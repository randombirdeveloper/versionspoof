using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Infrastructure.Interop;
using VersionSpoof.Infrastructure.Services;
using VersionSpoof.Service;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed class GlobalModeTests
{
    [Fact]
    public void GlobalCommandRoundTripsWithoutBecomingCommandSession()
    {
        var catalog = new BuiltInPresetCatalog();
        var profile = new SpoofProfile { TargetScope = TargetScope.MachineWide };
        var command = new CliCommandFormatter(catalog).FormatCommand(profile);
        Assert.Contains(" --global", command, StringComparison.Ordinal);
        Assert.DoesNotContain(" --session", command, StringComparison.Ordinal);
        var parser = new CliArgumentParser();
        var parsed = parser.Parse(["--global", "--preset", "win7_sp1", "--global-all-sessions", "--global-existing", "--global-exclude", @"C:\Tools\skip.exe", "--global-ifeo", "Unity Hub.exe"]);
        Assert.False(parsed.HasErrors);
        Assert.True(parsed.GlobalAllSessions);
        Assert.True(parsed.GlobalIncludeExisting);
        Assert.Single(parsed.GlobalExcludedPaths);
        Assert.Single(parsed.GlobalIfeoTargets);
        Assert.Equal("Unity Hub.exe", parsed.GlobalIfeoTargets[0]);
        var restored = parser.BuildProfile(parsed, catalog);
        Assert.Equal(TargetScope.MachineWide, restored.TargetScope);
        Assert.False(restored.StartsCommandSession());
        Assert.Equal(7601u, restored.Build);
    }

    [Fact]
    public void GlobalIfeoRequiresValue()
    {
        var parsed = new CliArgumentParser().Parse(["--global", "--global-ifeo"]);
        Assert.True(parsed.HasErrors);
        Assert.Equal("Cli_Error_MissingValue", parsed.ErrorKey);
    }

    [Fact]
    public void LegacyAllApplicationsStillMeansCommandSession()
    {
        Assert.True(new SpoofProfile { TargetScope = TargetScope.AllApplications }.StartsCommandSession());
    }

    [Fact]
    public void ServiceStartsDisabledAndRejectsInvalidRequestsWithoutEnabling()
    {
        using var engine = CreateEngine();
        Assert.False(engine.Handle(new("status")).Status.Enabled);
        Assert.Equal(87, engine.Handle(new("enable")).Error);
        Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 0, false, []))).Error);
        Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), null, false, ["relative.exe"]))).Error);
        Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile { Build = 65536 }, null, false, []))).Error);
        Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile { ProductName = null! }, null, false, []))).Error);
        Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], ["explorer.exe"]))).Error);
        Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], [@"C:\Apps\Unity Hub.exe"]))).Error);
        Assert.False(engine.Handle(new("status")).Status.Enabled);
    }

    [Fact]
    public void ServicePolicyCanBeEnabledAndDisabledWithoutStartingProcessMonitor()
    {
        using var engine = CreateEngine();
        var enabled = engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [])));
        Assert.True(enabled.Status.Enabled);
        Assert.NotNull(enabled.Status.Telemetry);
        Assert.False(engine.Handle(new("disable")).Status.Enabled);
        Assert.Empty(engine.Handle(new("status")).Status.Processes);
    }

    [Fact]
    public void IfeoTargetValidationBlocksSystemAndMalformedNames()
    {
        Assert.True(IfeoRegistrationManager.IsValidTargetName("Unity Hub.exe"));
        Assert.True(IfeoRegistrationManager.IsValidTargetName("MyApp_64.EXE"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName(string.Empty));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("   "));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("notepad.dll"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName(@"C:\Apps\app.exe"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName(@"..\app.exe"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("explorer.exe"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("csrss.exe"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("svchost.exe"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("VersionSpoof.exe"));
        Assert.False(IfeoRegistrationManager.IsValidTargetName("VersionSpoofHelper64.exe"));
    }

    [Fact]
    public unsafe void SharedPolicyPublisherPublishesReadsHeartbeatsAndDisables()
    {
        var mappingName = $@"Local\VersionSpoofPolicy_Test_{Guid.NewGuid():N}";
        using var publisher = new SharedPolicyPublisher(mappingName, NullLogger<SharedPolicyPublisher>.Instance);
        var reader = new SharedPolicyStatusReader(mappingName);
        var profile = new SpoofProfile
        {
            Major = 10,
            Minor = 0,
            Build = 26200,
            Revision = 2894,
            ProductName = "Windows 11 Pro",
            DisplayVersion = "25H2",
            ReleaseId = "2009",
            EditionId = "Professional"
        };
        var ruleProfile = new SpoofProfile
        {
            Major = 6,
            Minor = 1,
            Build = 7601,
            Revision = 17514,
            ProductName = "Windows 7 Ultimate",
            DisplayVersion = "SP1",
            ReleaseId = "7601",
            EditionId = "Ultimate"
        };
        var policy = new GlobalSpoofPolicy(
            profile,
            2,
            false,
            [@"C:\Tools\skip.exe"],
            AppRules: [new GlobalAppRule("legacy-app.exe", ruleProfile)],
            OnlyMatchingRules: true);

        publisher.Publish(policy, @"C:\Program Files\VersionSpoof\Service\v1");
        Assert.True(publisher.IsActive);
        Assert.True(publisher.TryReadSnapshot(out var snapshot));
        Assert.Equal(GlobalProtocolConstants.PolicyMagic, snapshot.Magic);
        Assert.Equal(2u, snapshot.Version);
        Assert.Equal(GlobalProtocolConstants.PolicyVersion, snapshot.Version);
        Assert.Equal(145568u, snapshot.Size);
        Assert.Equal(1u, snapshot.Enabled);
        Assert.Equal(2, snapshot.TargetSessionId);
        Assert.Equal(1u, snapshot.ExcludedCount);
        Assert.True(snapshot.LauncherCount >= 4u);
        Assert.Equal(26200u, snapshot.Config.Build);
        Assert.True((snapshot.Config.Flags & (uint)SpoofLayerFlags.PropagateToChildren) != 0u);
        Assert.True((snapshot.FlagsMask & GlobalProtocolConstants.PolicyFlagOnlyMatchingRules) != 0u);
        Assert.Equal(1u, snapshot.AppRuleCount);
        var ruleEntry = snapshot.AppRules[0];
        var ruleTarget = new string(ruleEntry.Target);
        Assert.Equal("legacy-app.exe", ruleTarget);
        Assert.Equal(7601u, ruleEntry.Config.Build);
        Assert.Equal(0u, snapshot.Sequence & 1ul);

        Assert.True(reader.TryReadLiveEnabled(out var liveEnabled));
        Assert.True(liveEnabled);

        var seqBeforeHeartbeat = snapshot.Sequence;
        publisher.UpdateHeartbeat();
        Assert.True(publisher.TryReadSnapshot(out var afterHeartbeat));
        Assert.True(afterHeartbeat.Sequence > seqBeforeHeartbeat);
        Assert.Equal(0u, afterHeartbeat.Sequence & 1ul);

        publisher.Disable();
        Assert.False(publisher.IsActive);
        Assert.True(publisher.TryReadSnapshot(out var disabled));
        Assert.Equal(0u, disabled.Enabled);
        Assert.Equal(0u, disabled.AppRuleCount);

        Assert.True(reader.TryReadLiveEnabled(out var afterDisable));
        Assert.False(afterDisable);
    }

    [Fact]
    public void ResolveProfileForProcessMatchesFilenameFullPathFallbackAndOnlyMatchingRules()
    {
        using var engine = CreateEngine();
        var defaultProfile = new SpoofProfile { Build = 26200, ProductName = "Windows 11 Pro" };
        var filenameRuleProfile = new SpoofProfile { Build = 19045, ProductName = "Windows 10 Pro" };
        var fullPathRuleProfile = new SpoofProfile { Build = 7601, ProductName = "Windows 7 Ultimate" };
        GlobalAppRule[] rules =
        [
            new GlobalAppRule("target.exe", filenameRuleProfile),
            new GlobalAppRule(@"C:\Custom\Suite\special.exe", fullPathRuleProfile)
        ];

        var fallbackPolicy = new GlobalSpoofPolicy(
            defaultProfile,
            1,
            false,
            [],
            AppRules: rules,
            OnlyMatchingRules: false);

        var matchedByFilename = engine.ResolveProfileForProcess(@"D:\Apps\TARGET.EXE", fallbackPolicy);
        Assert.Same(filenameRuleProfile, matchedByFilename);

        var matchedByFullPath = engine.ResolveProfileForProcess(@"c:\custom\suite\special.exe", fallbackPolicy);
        Assert.Same(fullPathRuleProfile, matchedByFullPath);

        var differentPathSameName = engine.ResolveProfileForProcess(@"C:\Other\special.exe", fallbackPolicy);
        Assert.Same(defaultProfile, differentPathSameName);

        var unmatchedFallback = engine.ResolveProfileForProcess(@"C:\Apps\unmatched.exe", fallbackPolicy);
        Assert.Same(defaultProfile, unmatchedFallback);

        var strictPolicy = fallbackPolicy with { OnlyMatchingRules = true };
        Assert.Same(filenameRuleProfile, engine.ResolveProfileForProcess(@"C:\Any\target.exe", strictPolicy));
        Assert.Same(fullPathRuleProfile, engine.ResolveProfileForProcess(@"C:\Custom\Suite\special.exe", strictPolicy));
        Assert.Null(engine.ResolveProfileForProcess(@"C:\Apps\unmatched.exe", strictPolicy));
        Assert.Null(engine.ResolveProfileForProcess(@"C:\Other\special.exe", strictPolicy));
    }

    [Fact]
    public void EnableValidatesAppRulesAndReportsRuleAndPersistenceTelemetry()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"VersionSpoof_EngineTest_{Guid.NewGuid():N}");
        var policyFile = Path.Combine(tempRoot, "global-policy.json");
        try
        {
            var store = new PersistedPolicyStore(policyFile, NullLogger<PersistedPolicyStore>.Instance);
            using var engine = new GlobalEngine(
                new NativeProcessController(new FakeSpoofLauncher()),
                NullLogger<GlobalEngine>.Instance,
                persistedPolicy: store);

            Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], AppRules: [new GlobalAppRule(string.Empty, new SpoofProfile())]))).Error);
            Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], AppRules: [new GlobalAppRule("app.dll", new SpoofProfile())]))).Error);
            Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], AppRules: [new GlobalAppRule("app*.exe", new SpoofProfile())]))).Error);
            Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], AppRules: [new GlobalAppRule("app?.exe", new SpoofProfile())]))).Error);
            Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], AppRules: [new GlobalAppRule(@"sub\app.exe", new SpoofProfile())]))).Error);

            var tooManyRules = Enumerable.Range(1, GlobalProtocolConstants.MaxAppRules + 1)
                .Select(i => new GlobalAppRule($"app{i}.exe", new SpoofProfile()))
                .ToArray();
            Assert.Equal(87, engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [], AppRules: tooManyRules))).Error);
            Assert.False(engine.Handle(new("status")).Status.Enabled);

            GlobalAppRule[] validRules =
            [
                new GlobalAppRule("alpha.exe", new SpoofProfile { Build = 19045 }),
                new GlobalAppRule(@"C:\Apps\beta.exe", new SpoofProfile { Build = 7601 })
            ];
            var enabled = engine.Handle(new(
                "enable",
                new(
                    new SpoofProfile { Build = 26200 },
                    1,
                    false,
                    [],
                    AppRules: validRules,
                    OnlyMatchingRules: true,
                    PersistAcrossRestarts: true)));

            Assert.Equal(0, enabled.Error);
            Assert.True(enabled.Status.Enabled);
            Assert.NotNull(enabled.Status.Telemetry);
            Assert.Equal(2, enabled.Status.Telemetry.ActiveAppRules);
            Assert.True(enabled.Status.Telemetry.PersistedAcrossRestarts);
            Assert.True(File.Exists(policyFile));

            var disabled = engine.Handle(new("disable"));
            Assert.False(disabled.Status.Enabled);
            Assert.NotNull(disabled.Status.Telemetry);
            Assert.Equal(0, disabled.Status.Telemetry.ActiveAppRules);
            Assert.False(disabled.Status.Telemetry.PersistedAcrossRestarts);
            Assert.False(File.Exists(policyFile));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void PersistedPolicyStoreRoundTripsDeletesAndHandlesCorruptJson()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"VersionSpoof_PolicyStore_{Guid.NewGuid():N}");
        var policyFile = Path.Combine(tempRoot, "global-policy.json");
        try
        {
            var store = new PersistedPolicyStore(policyFile, NullLogger<PersistedPolicyStore>.Instance);
            Assert.Null(store.TryLoad());

            var policy = new GlobalSpoofPolicy(
                new SpoofProfile { Build = 26200, ProductName = "Windows 11 Pro", DisplayVersion = "25H2" },
                SessionId: 1,
                IncludeExisting: true,
                ExcludedPaths: [@"C:\Tools\skip.exe"],
                IfeoTargets: ["Unity Hub.exe"],
                AppRules:
                [
                    new GlobalAppRule("legacy.exe", new SpoofProfile { Major = 6, Minor = 1, Build = 7601, ProductName = "Windows 7 Ultimate" })
                ],
                OnlyMatchingRules: true,
                PersistAcrossRestarts: true);

            store.Save(policy);
            Assert.True(File.Exists(policyFile));

            var loaded = store.TryLoad();
            Assert.NotNull(loaded);
            Assert.Equal(26200u, loaded.Profile.Build);
            Assert.Equal(1, loaded.SessionId);
            Assert.True(loaded.IncludeExisting);
            Assert.True(loaded.OnlyMatchingRules);
            Assert.True(loaded.PersistAcrossRestarts);
            Assert.Equal([@"C:\Tools\skip.exe"], loaded.ExcludedPaths);
            Assert.NotNull(loaded.IfeoTargets);
            Assert.Equal(["Unity Hub.exe"], loaded.IfeoTargets);
            Assert.NotNull(loaded.AppRules);
            var loadedRule = Assert.Single(loaded.AppRules);
            Assert.Equal("legacy.exe", loadedRule.Target);
            Assert.Equal(7601u, loadedRule.Profile.Build);

            store.Delete();
            Assert.False(File.Exists(policyFile));
            Assert.Null(store.TryLoad());

            Directory.CreateDirectory(tempRoot);
            File.WriteAllText(policyFile, "{ invalid json content");
            Assert.Null(store.TryLoad());
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void StaleServiceCleanupRemovesOnlyStaleSiblingsAndPreservesActiveDirectory()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"VersionSpoof_StaleCleanup_{Guid.NewGuid():N}");
        var activeDir = Path.Combine(tempRoot, "active_v3");
        var staleDir1 = Path.Combine(tempRoot, "stale_v1");
        var staleDir2 = Path.Combine(tempRoot, "stale_v2");
        try
        {
            Directory.CreateDirectory(activeDir);
            Directory.CreateDirectory(staleDir1);
            Directory.CreateDirectory(staleDir2);
            var activeFile = Path.Combine(activeDir, "VersionSpoof.Service.exe");
            File.WriteAllText(activeFile, "active");
            File.WriteAllText(Path.Combine(staleDir1, "old.dll"), "stale1");
            File.WriteAllText(Path.Combine(staleDir2, "old.dll"), "stale2");

            var removed = StaleServiceCleanup.CleanUnlockedSiblingsInRoot(tempRoot, activeDir);

            Assert.Equal(2, removed);
            Assert.True(Directory.Exists(activeDir));
            Assert.True(File.Exists(activeFile));
            Assert.False(Directory.Exists(staleDir1));
            Assert.False(Directory.Exists(staleDir2));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ProcessClassificationRoutesLaunchersUserAppsAndWindowsCorrectly()
    {
        using var engine = CreateEngine();
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var policy = new GlobalSpoofPolicy(new SpoofProfile(), 1, false, [@"C:\Tools\Excluded.exe"]);
        engine.Handle(new("enable", policy));
        var now = DateTime.UtcNow.AddSeconds(5).ToFileTimeUtc();
        var past = DateTime.UtcNow.AddMinutes(-5).ToFileTimeUtc();

        Assert.Equal(ProcessClassification.LauncherOnly, engine.ClassifyProcess(Path.Combine(winDir, "explorer.exe"), 1, past, policy, false));
        Assert.Equal(ProcessClassification.LauncherOnly, engine.ClassifyProcess(Path.Combine(winDir, "System32", "cmd.exe"), 1, past, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(Path.Combine(winDir, "System32", "cmd.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(Path.Combine(winDir, "System32", "systeminfo.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(Path.Combine(winDir, "System32", "winver.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(Path.Combine(winDir, "System32", "wmic.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(Path.Combine(winDir, "System32", "reg.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.LauncherOnly, engine.ClassifyProcess(@"C:\Program Files\WindowsApps\WindowsTerminal.exe", 1, past, policy, false));
        Assert.Equal(
            ProcessClassification.Skip,
            engine.ClassifyProcess(
                @"C:\Program Files\WindowsApps\Microsoft.WindowsStore_22401.1401.0.0_x64__8wekyb3d8bbwe\WinStore.App.exe",
                1,
                now,
                policy,
                false));
        var includeExistingPolicy = policy with { IncludeExisting = true };
        Assert.Equal(
            ProcessClassification.Skip,
            engine.ClassifyProcess(
                @"C:\Program Files\WindowsApps\Microsoft.WindowsStore_22401.1401.0.0_x64__8wekyb3d8bbwe\WinStore.App.exe",
                1,
                past,
                includeExistingPolicy,
                false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(Path.Combine(winDir, "System32", "notepad.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(Path.Combine(winDir, "System32", "svchost.exe"), 1, now, policy, false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(@"C:\Program Files\Unity Hub\Unity Hub.exe", 0, now, policy, false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(@"C:\Program Files\Unity Hub\Unity Hub.exe", 2, now, policy, false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(@"C:\Tools\Excluded.exe", 1, now, policy, false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(@"C:\Apps\VersionSpoof.exe", 1, now, policy, false));
        Assert.Equal(ProcessClassification.Skip, engine.ClassifyProcess(@"C:\Program Files\Unity Hub\Unity Hub.exe", 1, past, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(@"C:\Program Files\Unity Hub\Unity Hub.exe", 1, now, policy, false));
        Assert.Equal(ProcessClassification.FullSpoof, engine.ClassifyProcess(@"C:\Program Files\Unity Hub\Unity Hub.exe", 1, past, policy, false, ignoreIncludeExisting: true));
    }

    [Fact]
    public async Task BrokerReturnsSkipWhenGlobalModeIsDisabled()
    {
        using var engine = CreateEngine();
        var request = new NativeBrokerInjectRequest
        {
            Size = 32u,
            Version = GlobalProtocolConstants.BrokerVersion,
            ProcessId = (uint)Environment.ProcessId,
            ParentProcessId = 0u,
            CreatedFileTime = 0ul,
            DesiredMode = GlobalProtocolConstants.BrokerModeFullSpoof
        };

        var response = await engine.HandleBrokerRequestAsync(request, CancellationToken.None);
        Assert.Equal(0u, response.Win32Error);
        Assert.Equal(GlobalProtocolConstants.BrokerModeSkip, response.AppliedMode);
    }

    [Fact]
    public void ExistingShellLauncherRemainsLauncherOnlyOnLeaseRenewal()
    {
        using var engine = CreateEngine();
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var policy = new GlobalSpoofPolicy(new SpoofProfile(), 1, false, []);
        engine.Handle(new("enable", policy));
        var past = DateTime.UtcNow.AddMinutes(-5).ToFileTimeUtc();

        Assert.Equal(
            ProcessClassification.LauncherOnly,
            engine.ClassifyProcess(
                Path.Combine(winDir, "System32", "cmd.exe"),
                1,
                past,
                policy,
                isAlreadyActive: true,
                previousCaptureMode: GlobalCaptureMode.LauncherOnly));

        Assert.Equal(
            ProcessClassification.LauncherOnly,
            engine.ClassifyProcess(
                Path.Combine(winDir, "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
                1,
                past,
                policy,
                isAlreadyActive: true,
                previousCaptureMode: GlobalCaptureMode.LauncherOnly));
    }

    [Fact]
    public void GlobalSpoofResponsePreservesErrorDetail()
    {
        var status = new GlobalSpoofStatus(false, []);
        var response = new GlobalSpoofResponse(status, 2, "Missing service payload");

        Assert.False(response.Status.Enabled);
        Assert.Equal(2, response.Error);
        Assert.Equal("Missing service payload", response.ErrorDetail);
    }

    [Fact]
    public async Task BrokerRejectsInvalidClientProcessIdAndZeroCreatedFileTime()
    {
        using var engine = CreateEngine();
        var enabled = engine.Handle(new("enable", new(new SpoofProfile(), 1, false, [])));
        Assert.Equal(0, enabled.Error);

        var request = new NativeBrokerInjectRequest
        {
            Size = 32u,
            Version = GlobalProtocolConstants.BrokerVersion,
            ProcessId = (uint)Environment.ProcessId,
            ParentProcessId = 0u,
            CreatedFileTime = 0ul,
            DesiredMode = GlobalProtocolConstants.BrokerModeFullSpoof
        };

        var zeroClientResponse = await engine.HandleBrokerRequestAsync(request, 0u, CancellationToken.None);
        Assert.Equal(5u, zeroClientResponse.Win32Error);
        Assert.Equal(GlobalProtocolConstants.BrokerModeSkip, zeroClientResponse.AppliedMode);

        var zeroCreatedResponse = await engine.HandleBrokerRequestAsync(request, (uint)Environment.ProcessId, CancellationToken.None);
        Assert.Equal(6u, zeroCreatedResponse.Win32Error);
        Assert.Equal(GlobalProtocolConstants.BrokerModeSkip, zeroCreatedResponse.AppliedMode);
    }

    [Fact]
    public unsafe void SharedPolicyPublisherNormalizesForwardSlashesInExcludedPathsAndAppRules()
    {
        var mappingName = $@"Local\VersionSpoofPolicy_Test_{Guid.NewGuid():N}";
        using var publisher = new SharedPolicyPublisher(mappingName, NullLogger<SharedPolicyPublisher>.Instance);
        var policy = new GlobalSpoofPolicy(
            new SpoofProfile { Build = 26200 },
            1,
            false,
            ["C:/Tools/skip/app.exe"],
            AppRules: [new GlobalAppRule("D:/Custom/legacy.exe", new SpoofProfile { Build = 7601 })]);

        publisher.Publish(policy, @"C:\Program Files\VersionSpoof\Service\v1");

        Assert.True(publisher.TryReadSnapshot(out var snapshot));
        Assert.Equal(1u, snapshot.ExcludedCount);
        Assert.Equal(@"C:\Tools\skip\app.exe", new string(snapshot.ExcludedPaths));
        Assert.Equal(1u, snapshot.AppRuleCount);
        var ruleEntry = snapshot.AppRules[0];
        Assert.Equal(@"D:\Custom\legacy.exe", new string(ruleEntry.Target));
    }

    private static GlobalEngine CreateEngine() => new(new NativeProcessController(new FakeSpoofLauncher()), NullLogger<GlobalEngine>.Instance);
}
