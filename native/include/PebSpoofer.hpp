#pragma once

#include "SpoofConfig.hpp"
#include <intrin.h>

namespace vspoof {

class PebSpoofer {
public:
    struct PebOsVersionState {
        ULONG osMajorVersion;
        ULONG osMinorVersion;
        USHORT osBuildNumber;
        USHORT osCSDVersion;
    };

    static inline bool Apply(const SpoofConfig& cfg) noexcept
    {
        AcquireSRWLockExclusive(&s_lock);

        uint8_t* peb = GetCurrentPebPtr();
        if (!peb)
        {
            ReleaseSRWLockExclusive(&s_lock);
            return false;
        }

        if (!s_captured)
        {
            if (!ValidateLayout(peb))
            {
                ReleaseSRWLockExclusive(&s_lock);
                return false;
            }
            ReadRaw(peb, s_original);
            s_captured = true;
        }

        PebOsVersionState spoofed = {};
        spoofed.osMajorVersion = cfg.major;
        spoofed.osMinorVersion = cfg.minor;
        spoofed.osBuildNumber  = static_cast<USHORT>(cfg.build & 0xFFFFu);
        spoofed.osCSDVersion   = static_cast<USHORT>((cfg.servicePack & 0xFFu) << 8);

        WriteRaw(peb, spoofed);
        s_spoofed = true;

        ReleaseSRWLockExclusive(&s_lock);
        return true;
    }

    static inline bool Restore() noexcept
    {
        AcquireSRWLockExclusive(&s_lock);

        if (!s_captured || !s_spoofed)
        {
            ReleaseSRWLockExclusive(&s_lock);
            return false;
        }

        uint8_t* peb = GetCurrentPebPtr();
        if (!peb)
        {
            ReleaseSRWLockExclusive(&s_lock);
            return false;
        }

        WriteRaw(peb, s_original);
        s_spoofed = false;

        ReleaseSRWLockExclusive(&s_lock);
        return true;
    }

private:
#if defined(_WIN64)
    static constexpr size_t kOffOSMajorVersion = 0x118;
    static constexpr size_t kOffOSMinorVersion = 0x11C;
    static constexpr size_t kOffOSBuildNumber  = 0x120;
    static constexpr size_t kOffOSCSDVersion   = 0x122;
    static constexpr size_t kOffOSPlatformId   = 0x124;
#else
    static constexpr size_t kOffOSMajorVersion = 0x0A4;
    static constexpr size_t kOffOSMinorVersion = 0x0A8;
    static constexpr size_t kOffOSBuildNumber  = 0x0AC;
    static constexpr size_t kOffOSCSDVersion   = 0x0AE;
    static constexpr size_t kOffOSPlatformId   = 0x0B0;
#endif

    static inline uint8_t* GetCurrentPebPtr() noexcept
    {
#if defined(_WIN64)
        return reinterpret_cast<uint8_t*>(__readgsqword(0x60));
#else
        return reinterpret_cast<uint8_t*>(__readfsdword(0x30));
#endif
    }

    static inline bool ValidateLayout(const uint8_t* peb) noexcept
    {
        if (!peb)
            return false;

        const ULONG platformId =
            *reinterpret_cast<const volatile ULONG*>(peb + kOffOSPlatformId);
        const ULONG major =
            *reinterpret_cast<const volatile ULONG*>(peb + kOffOSMajorVersion);

        return platformId == VER_PLATFORM_WIN32_NT && major >= 5u && major <= 100u;
    }

    static inline void ReadRaw(const uint8_t* peb, PebOsVersionState& out) noexcept
    {
        out.osMajorVersion =
            *reinterpret_cast<const volatile ULONG*>(peb + kOffOSMajorVersion);
        out.osMinorVersion =
            *reinterpret_cast<const volatile ULONG*>(peb + kOffOSMinorVersion);
        out.osBuildNumber =
            *reinterpret_cast<const volatile USHORT*>(peb + kOffOSBuildNumber);
        out.osCSDVersion =
            *reinterpret_cast<const volatile USHORT*>(peb + kOffOSCSDVersion);
    }

    static inline void WriteRaw(uint8_t* peb, const PebOsVersionState& state) noexcept
    {
        *reinterpret_cast<volatile ULONG*>(peb + kOffOSMajorVersion) = state.osMajorVersion;
        *reinterpret_cast<volatile ULONG*>(peb + kOffOSMinorVersion) = state.osMinorVersion;
        *reinterpret_cast<volatile USHORT*>(peb + kOffOSBuildNumber) = state.osBuildNumber;
        *reinterpret_cast<volatile USHORT*>(peb + kOffOSCSDVersion)  = state.osCSDVersion;
    }

    static inline SRWLOCK s_lock = SRWLOCK_INIT;
    static inline bool s_captured = false;
    static inline bool s_spoofed = false;
    static inline PebOsVersionState s_original = {};
};

}
