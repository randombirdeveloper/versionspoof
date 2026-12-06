#include "SpoofConfig.hpp"
#include "PebSpoofer.hpp"
#include "OsVersionHooks.hpp"
#include "RegistryHooks.hpp"
#include "FileVersionHooks.hpp"
#include "ChildProcessHooks.hpp"
#include <MinHook.h>

namespace vspoof {

class HookController {
public:
    static inline bool Attach() noexcept
    {
        SpoofConfig cfg = {};
        if (!SpoofConfigLoader::LoadFromEnvironment(cfg))
            return true;

        SpoofConfigStore::Set(cfg);

        if (cfg.HasFlag(SpoofFlags::SpoofPeb))
        {
            PebSpoofer::Apply(cfg);
        }

        if (MH_Initialize() != MH_OK)
            return true;

        s_minHookInitialized = true;

        OsVersionHooks::Install(cfg);

        if (cfg.HasFlag(SpoofFlags::SpoofRegistry))
        {
            RegistryHooks::Install();
        }

        if (cfg.HasFlag(SpoofFlags::SpoofSystemFiles))
        {
            FileVersionHooks::Install();
        }

        if (cfg.HasFlag(SpoofFlags::PropagateToChildren))
        {
            ChildProcessHooks::Install();
        }

        MH_EnableHook(MH_ALL_HOOKS);
        return true;
    }

    static inline void Detach(bool processTerminating) noexcept
    {
        PebSpoofer::Restore();
        SpoofConfigStore::Clear();

        if (!processTerminating && s_minHookInitialized)
        {
            MH_DisableHook(MH_ALL_HOOKS);
            MH_Uninitialize();
            FileVersionHooks::ClearTrackedBlocks();
            RegistryHooks::Cleanup();
            ChildProcessHooks::Cleanup();
            s_minHookInitialized = false;
        }
    }

private:
    static inline bool s_minHookInitialized = false;
};

}

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved)
{
    switch (fdwReason)
    {
    case DLL_PROCESS_ATTACH:
        DisableThreadLibraryCalls(hinstDLL);
        vspoof::HookController::Attach();
        break;

    case DLL_PROCESS_DETACH:
        vspoof::HookController::Detach(lpvReserved != nullptr);
        break;

    default:
        break;
    }

    return TRUE;
}
