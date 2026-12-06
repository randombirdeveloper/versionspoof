#pragma once

#include "SpoofConfig.hpp"
#include <winternl.h>
#include <MinHook.h>

namespace vspoof {

class RegistryHooks {
public:
    static inline bool Install() noexcept
    {
        HMODULE hNtDll = GetModuleHandleW(L"ntdll.dll");
        if (!hNtDll)
            return false;

        s_ntQueryObjectFn = reinterpret_cast<PFN_NtQueryObject>(
            GetProcAddress(hNtDll, "NtQueryObject")
        );
        if (!s_ntQueryObjectFn)
            return false;

        if (s_tlsSlot == TLS_OUT_OF_INDEXES)
        {
            s_tlsSlot = TlsAlloc();
            if (s_tlsSlot == TLS_OUT_OF_INDEXES)
                return false;
        }

        LPVOID pNtQueryValueKey = reinterpret_cast<LPVOID>(
            GetProcAddress(hNtDll, "NtQueryValueKey")
        );
        if (!pNtQueryValueKey)
            return false;

        if (MH_CreateHook(
                pNtQueryValueKey,
                reinterpret_cast<LPVOID>(&NtQueryValueKey_hook),
                reinterpret_cast<LPVOID*>(&s_ntQueryValueKeyOrig)
            ) != MH_OK)
        {
            return false;
        }

        LPVOID pNtEnumerateValueKey = reinterpret_cast<LPVOID>(
            GetProcAddress(hNtDll, "NtEnumerateValueKey")
        );
        if (pNtEnumerateValueKey)
        {
            MH_CreateHook(
                pNtEnumerateValueKey,
                reinterpret_cast<LPVOID>(&NtEnumerateValueKey_hook),
                reinterpret_cast<LPVOID*>(&s_ntEnumerateValueKeyOrig)
            );
        }

        return true;
    }

    static inline void Cleanup() noexcept
    {
        if (s_tlsSlot != TLS_OUT_OF_INDEXES)
        {
            TlsFree(s_tlsSlot);
            s_tlsSlot = TLS_OUT_OF_INDEXES;
        }
    }

private:
    static constexpr NTSTATUS kStatusSuccess        = static_cast<NTSTATUS>(0x00000000L);
    static constexpr NTSTATUS kStatusBufferOverflow = static_cast<NTSTATUS>(0x80000005L);
    static constexpr NTSTATUS kStatusBufferTooSmall = static_cast<NTSTATUS>(0xC0000023L);

    static constexpr ULONG kObjectNameInformation             = 1u;
    static constexpr ULONG kKeyValueBasicInformation          = 0u;
    static constexpr ULONG kKeyValueFullInformation           = 1u;
    static constexpr ULONG kKeyValuePartialInformation        = 2u;
    static constexpr ULONG kKeyValueFullInformationAlign64    = 3u;
    static constexpr ULONG kKeyValuePartialInformationAlign64 = 4u;

    struct KeyValueBasicInfo {
        ULONG TitleIndex;
        ULONG Type;
        ULONG NameLength;
        WCHAR Name[1];
    };

    struct KeyValueFullInfo {
        ULONG TitleIndex;
        ULONG Type;
        ULONG DataOffset;
        ULONG DataLength;
        ULONG NameLength;
        WCHAR Name[1];
    };

    struct KeyValuePartialInfo {
        ULONG TitleIndex;
        ULONG Type;
        ULONG DataLength;
        UCHAR Data[1];
    };

    struct KeyValuePartialInfoAlign64 {
        ULONG Type;
        ULONG DataLength;
        UCHAR Data[1];
    };

    struct ObjectNameInfo {
        UNICODE_STRING Name;
    };

    static_assert(offsetof(KeyValueBasicInfo, Name) == 12);
    static_assert(offsetof(KeyValueFullInfo, Name) == 20);
    static_assert(offsetof(KeyValuePartialInfo, Data) == 12);
    static_assert(offsetof(KeyValuePartialInfoAlign64, Data) == 8);

    enum class SpoofValueKind : uint8_t {
        None = 0,
        CurrentMajorVersionNumber,
        CurrentMinorVersionNumber,
        CurrentBuild,
        CurrentBuildNumber,
        CurrentVersion,
        UBR,
        DisplayVersion,
        ReleaseId,
        ProductName,
        EditionID,
        BuildLab,
        BuildLabEx,
    };

    struct SpoofValueMeta {
        SpoofValueKind kind;
        const WCHAR* canonicalName;
        ULONG canonicalNameBytes;
    };

    static constexpr WCHAR kNameMajor[]          = L"CurrentMajorVersionNumber";
    static constexpr WCHAR kNameMinor[]          = L"CurrentMinorVersionNumber";
    static constexpr WCHAR kNameBuild[]          = L"CurrentBuild";
    static constexpr WCHAR kNameBuildNumber[]    = L"CurrentBuildNumber";
    static constexpr WCHAR kNameCurrentVersion[] = L"CurrentVersion";
    static constexpr WCHAR kNameUbr[]            = L"UBR";
    static constexpr WCHAR kNameDisplayVersion[] = L"DisplayVersion";
    static constexpr WCHAR kNameReleaseId[]      = L"ReleaseId";
    static constexpr WCHAR kNameProductName[]    = L"ProductName";
    static constexpr WCHAR kNameEditionId[]      = L"EditionID";
    static constexpr WCHAR kNameBuildLab[]       = L"BuildLab";
    static constexpr WCHAR kNameBuildLabEx[]     = L"BuildLabEx";

#if defined(_M_ARM64) || defined(__aarch64__)
    static constexpr WCHAR kBuildArchTag[] = L"arm64fre";
#elif defined(_WIN64)
    static constexpr WCHAR kBuildArchTag[] = L"amd64fre";
#else
    static constexpr WCHAR kBuildArchTag[] = L"x86fre";
#endif

    static constexpr WCHAR kTargetKeyNative[] =
        L"\\REGISTRY\\MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion";
    static constexpr WCHAR kTargetKeyWow64[] =
        L"\\REGISTRY\\MACHINE\\SOFTWARE\\WOW6432Node\\Microsoft\\Windows NT\\CurrentVersion";

    static constexpr size_t kTargetKeyNativeCch =
        (sizeof(kTargetKeyNative) / sizeof(WCHAR)) - 1;
    static constexpr size_t kTargetKeyWow64Cch =
        (sizeof(kTargetKeyWow64) / sizeof(WCHAR)) - 1;

    using PFN_NtQueryObject = NTSTATUS (NTAPI *)(
        HANDLE,
        ULONG,
        PVOID,
        ULONG,
        PULONG
    );

    using PFN_NtQueryValueKey = NTSTATUS (NTAPI *)(
        HANDLE,
        PUNICODE_STRING,
        ULONG,
        PVOID,
        ULONG,
        PULONG
    );

    using PFN_NtEnumerateValueKey = NTSTATUS (NTAPI *)(
        HANDLE,
        ULONG,
        ULONG,
        PVOID,
        ULONG,
        PULONG
    );

    static inline PFN_NtQueryObject s_ntQueryObjectFn = nullptr;
    static inline PFN_NtQueryValueKey s_ntQueryValueKeyOrig = nullptr;
    static inline PFN_NtEnumerateValueKey s_ntEnumerateValueKeyOrig = nullptr;
    static inline DWORD s_tlsSlot = TLS_OUT_OF_INDEXES;

    struct RecursionGuard {
        DWORD savedLastError;
        bool active;

        RecursionGuard() noexcept
            : savedLastError(GetLastError()), active(false)
        {
            if (s_tlsSlot != TLS_OUT_OF_INDEXES)
            {
                if (TlsGetValue(s_tlsSlot) != nullptr)
                {
                    SetLastError(savedLastError);
                    return;
                }
                TlsSetValue(s_tlsSlot, reinterpret_cast<LPVOID>(1));
                active = true;
            }
            SetLastError(savedLastError);
        }

        ~RecursionGuard() noexcept
        {
            if (active && s_tlsSlot != TLS_OUT_OF_INDEXES)
            {
                const DWORD err = GetLastError();
                TlsSetValue(s_tlsSlot, nullptr);
                SetLastError(err);
            }
        }

        [[nodiscard]] bool IsReentering() const noexcept
        {
            return s_tlsSlot != TLS_OUT_OF_INDEXES && !active;
        }

        RecursionGuard(const RecursionGuard&) = delete;
        RecursionGuard& operator=(const RecursionGuard&) = delete;
    };

    static inline bool IsPossibleSpoofNameBytes(ULONG nameBytes) noexcept
    {
        if (nameBytes == 0u || (nameBytes & 1u) != 0u)
            return false;

        switch (nameBytes / sizeof(WCHAR))
        {
        case 3:
        case 8:
        case 9:
        case 10:
        case 11:
        case 12:
        case 14:
        case 18:
        case 25:
            return true;
        default:
            return false;
        }
    }

    static inline SpoofValueMeta MatchSpoofValueNameBuffer(const WCHAR* buf, ULONG nameBytes) noexcept
    {
        if (!buf || nameBytes == 0u || (nameBytes & 1u) != 0u)
            return { SpoofValueKind::None, nullptr, 0u };

        const size_t cch = nameBytes / sizeof(WCHAR);

        switch (cch)
        {
        case 3:
            if (StringUtils::AsciiEqualsIW(buf, kNameUbr, 3))
                return { SpoofValueKind::UBR, kNameUbr, 3 * sizeof(WCHAR) };
            break;

        case 8:
            if (StringUtils::AsciiEqualsIW(buf, kNameBuildLab, 8))
                return { SpoofValueKind::BuildLab, kNameBuildLab, 8 * sizeof(WCHAR) };
            break;

        case 9:
            if (StringUtils::AsciiEqualsIW(buf, kNameReleaseId, 9))
                return { SpoofValueKind::ReleaseId, kNameReleaseId, 9 * sizeof(WCHAR) };
            if (StringUtils::AsciiEqualsIW(buf, kNameEditionId, 9))
                return { SpoofValueKind::EditionID, kNameEditionId, 9 * sizeof(WCHAR) };
            break;

        case 10:
            if (StringUtils::AsciiEqualsIW(buf, kNameBuildLabEx, 10))
                return { SpoofValueKind::BuildLabEx, kNameBuildLabEx, 10 * sizeof(WCHAR) };
            break;

        case 11:
            if (StringUtils::AsciiEqualsIW(buf, kNameProductName, 11))
                return { SpoofValueKind::ProductName, kNameProductName, 11 * sizeof(WCHAR) };
            break;

        case 12:
            if (StringUtils::AsciiEqualsIW(buf, kNameBuild, 12))
                return { SpoofValueKind::CurrentBuild, kNameBuild, 12 * sizeof(WCHAR) };
            break;

        case 14:
            if (StringUtils::AsciiEqualsIW(buf, kNameDisplayVersion, 14))
                return { SpoofValueKind::DisplayVersion, kNameDisplayVersion, 14 * sizeof(WCHAR) };
            if (StringUtils::AsciiEqualsIW(buf, kNameCurrentVersion, 14))
                return { SpoofValueKind::CurrentVersion, kNameCurrentVersion, 14 * sizeof(WCHAR) };
            break;

        case 18:
            if (StringUtils::AsciiEqualsIW(buf, kNameBuildNumber, 18))
                return { SpoofValueKind::CurrentBuildNumber, kNameBuildNumber, 18 * sizeof(WCHAR) };
            break;

        case 25:
            if (StringUtils::AsciiEqualsIW(buf, kNameMajor, 25))
                return { SpoofValueKind::CurrentMajorVersionNumber, kNameMajor, 25 * sizeof(WCHAR) };
            if (StringUtils::AsciiEqualsIW(buf, kNameMinor, 25))
                return { SpoofValueKind::CurrentMinorVersionNumber, kNameMinor, 25 * sizeof(WCHAR) };
            break;

        default:
            break;
        }

        return { SpoofValueKind::None, nullptr, 0u };
    }

    static inline SpoofValueMeta MatchSpoofValueName(PUNICODE_STRING valueName) noexcept
    {
        if (!valueName)
            return { SpoofValueKind::None, nullptr, 0u };
        return MatchSpoofValueNameBuffer(valueName->Buffer, valueName->Length);
    }

    static inline bool IsTargetCurrentVersionKey(HANDLE keyHandle) noexcept
    {
        if (!keyHandle || !s_ntQueryObjectFn)
            return false;

        alignas(8) BYTE buffer[512] = {};
        ULONG returnLength = 0;

        const NTSTATUS status = s_ntQueryObjectFn(
            keyHandle,
            kObjectNameInformation,
            buffer,
            sizeof(buffer),
            &returnLength
        );
        if (!NT_SUCCESS(status) || returnLength < sizeof(ObjectNameInfo))
            return false;

        const auto* nameInfo = reinterpret_cast<const ObjectNameInfo*>(buffer);
        if (!nameInfo->Name.Buffer || nameInfo->Name.Length == 0u || (nameInfo->Name.Length & 1u) != 0u)
            return false;

        const auto* namePtrBytes = reinterpret_cast<const BYTE*>(nameInfo->Name.Buffer);
        if (namePtrBytes < buffer ||
            static_cast<size_t>(namePtrBytes - buffer) > sizeof(buffer) ||
            nameInfo->Name.Length > sizeof(buffer) - static_cast<size_t>(namePtrBytes - buffer))
        {
            return false;
        }

        const size_t cch = nameInfo->Name.Length / sizeof(WCHAR);
        const WCHAR* str = nameInfo->Name.Buffer;

        if (cch == kTargetKeyNativeCch)
            return StringUtils::AsciiEqualsIW(str, kTargetKeyNative, kTargetKeyNativeCch);

        if (cch == kTargetKeyWow64Cch)
            return StringUtils::AsciiEqualsIW(str, kTargetKeyWow64, kTargetKeyWow64Cch);

        return false;
    }

    static inline NTSTATUS WriteSpoofedKeyValueInfo(
        ULONG infoClass,
        PVOID outBuffer,
        ULONG outLength,
        PULONG resultLength,
        ULONG regType,
        const WCHAR* canonicalName,
        ULONG canonicalNameBytes,
        const void* dataPtr,
        ULONG dataSize
    ) noexcept
    {
        if (!resultLength || (outLength > 0u && !outBuffer) ||
            (dataSize > 0u && !dataPtr) || (canonicalNameBytes > 0u && !canonicalName))
        {
            return kStatusBufferTooSmall;
        }

        BYTE* out = static_cast<BYTE*>(outBuffer);

        switch (infoClass)
        {
        case kKeyValuePartialInformation:
        {
            static constexpr ULONG kHeaderSize =
                static_cast<ULONG>(offsetof(KeyValuePartialInfo, Data));
            if (dataSize > (UINT32_MAX - kHeaderSize))
                return kStatusBufferTooSmall;
            const ULONG requiredSize = kHeaderSize + dataSize;
            *resultLength = requiredSize;

            if (outLength < kHeaderSize)
                return kStatusBufferTooSmall;

            auto* hdr = reinterpret_cast<KeyValuePartialInfo*>(out);
            hdr->TitleIndex = 0u;
            hdr->Type       = regType;
            hdr->DataLength = dataSize;

            const ULONG avail  = outLength - kHeaderSize;
            const ULONG toCopy = (avail < dataSize) ? avail : dataSize;
            if (toCopy > 0u)
                std::memcpy(out + kHeaderSize, dataPtr, toCopy);

            return (outLength < requiredSize) ? kStatusBufferOverflow : kStatusSuccess;
        }

        case kKeyValuePartialInformationAlign64:
        {
            static constexpr ULONG kHeaderSize =
                static_cast<ULONG>(offsetof(KeyValuePartialInfoAlign64, Data));
            if (dataSize > (UINT32_MAX - kHeaderSize))
                return kStatusBufferTooSmall;
            const ULONG requiredSize = kHeaderSize + dataSize;
            *resultLength = requiredSize;

            if (outLength < kHeaderSize)
                return kStatusBufferTooSmall;

            auto* hdr = reinterpret_cast<KeyValuePartialInfoAlign64*>(out);
            hdr->Type       = regType;
            hdr->DataLength = dataSize;

            const ULONG avail  = outLength - kHeaderSize;
            const ULONG toCopy = (avail < dataSize) ? avail : dataSize;
            if (toCopy > 0u)
                std::memcpy(out + kHeaderSize, dataPtr, toCopy);

            return (outLength < requiredSize) ? kStatusBufferOverflow : kStatusSuccess;
        }

        case kKeyValueFullInformation:
        case kKeyValueFullInformationAlign64:
        {
            static constexpr ULONG kHeaderSize =
                static_cast<ULONG>(offsetof(KeyValueFullInfo, Name));
            if (canonicalNameBytes > (UINT32_MAX - kHeaderSize - 7u))
                return kStatusBufferTooSmall;
            const ULONG nameEnd    = kHeaderSize + canonicalNameBytes;
            const ULONG dataOffset = (dataSize > 0u) ? ((nameEnd + 7u) & ~7u) : 0u;
            if (dataSize > 0u && dataSize > (UINT32_MAX - dataOffset))
                return kStatusBufferTooSmall;
            const ULONG requiredSize = (dataSize > 0u) ? (dataOffset + dataSize) : nameEnd;
            *resultLength = requiredSize;

            if (outLength < kHeaderSize)
                return kStatusBufferTooSmall;

            auto* hdr = reinterpret_cast<KeyValueFullInfo*>(out);
            hdr->TitleIndex = 0u;
            hdr->Type       = regType;
            hdr->DataOffset = dataOffset;
            hdr->DataLength = dataSize;
            hdr->NameLength = canonicalNameBytes;

            if (outLength > kHeaderSize && canonicalNameBytes > 0u)
            {
                const ULONG nameAvail = outLength - kHeaderSize;
                const ULONG nameCopy  = (nameAvail < canonicalNameBytes) ? nameAvail : canonicalNameBytes;
                std::memcpy(out + kHeaderSize, canonicalName, nameCopy);
            }

            if (dataSize > 0u && outLength > nameEnd && dataOffset > nameEnd)
            {
                const ULONG padEnd = (outLength < dataOffset) ? outLength : dataOffset;
                std::memset(out + nameEnd, 0, padEnd - nameEnd);
            }

            if (dataSize > 0u && outLength > dataOffset)
            {
                const ULONG dataAvail = outLength - dataOffset;
                const ULONG dataCopy  = (dataAvail < dataSize) ? dataAvail : dataSize;
                std::memcpy(out + dataOffset, dataPtr, dataCopy);
            }

            return (outLength < requiredSize) ? kStatusBufferOverflow : kStatusSuccess;
        }

        default:
            return kStatusBufferTooSmall;
        }
    }

    static inline bool BuildSpoofedValuePayload(
        SpoofValueKind kind,
        const SpoofConfig& cfg,
        DWORD* pDwordVal,
        WCHAR (&strBuf)[256],
        ULONG* pRegType,
        const void** ppDataPtr,
        ULONG* pDataSize
    ) noexcept
    {
        auto setWideString = [&](LPCWSTR src, size_t maxSrcCap) -> bool {
            size_t cch = wcsnlen(src, maxSrcCap);
            if (cch == 0u)
                return false;
            if (cch >= ARRAYSIZE(strBuf))
                cch = ARRAYSIZE(strBuf) - 1;
            std::memcpy(strBuf, src, cch * sizeof(WCHAR));
            strBuf[cch] = L'\0';
            *pRegType  = REG_SZ;
            *ppDataPtr = strBuf;
            *pDataSize = static_cast<ULONG>((cch + 1) * sizeof(WCHAR));
            return true;
        };

        switch (kind)
        {
        case SpoofValueKind::CurrentMajorVersionNumber:
            *pDwordVal = cfg.major;
            *pRegType  = REG_DWORD;
            *ppDataPtr = pDwordVal;
            *pDataSize = sizeof(DWORD);
            return true;

        case SpoofValueKind::CurrentMinorVersionNumber:
            *pDwordVal = cfg.minor;
            *pRegType  = REG_DWORD;
            *ppDataPtr = pDwordVal;
            *pDataSize = sizeof(DWORD);
            return true;

        case SpoofValueKind::UBR:
            *pDwordVal = cfg.revision;
            *pRegType  = REG_DWORD;
            *ppDataPtr = pDwordVal;
            *pDataSize = sizeof(DWORD);
            return true;

        case SpoofValueKind::CurrentBuild:
        case SpoofValueKind::CurrentBuildNumber:
        {
            const int written = swprintf(
                strBuf,
                ARRAYSIZE(strBuf),
                L"%lu",
                static_cast<unsigned long>(cfg.build)
            );
            if (written < 0)
                return false;
            *pRegType  = REG_SZ;
            *ppDataPtr = strBuf;
            *pDataSize = static_cast<ULONG>((written + 1) * sizeof(WCHAR));
            return true;
        }

        case SpoofValueKind::CurrentVersion:
        {
            const int written = (cfg.major >= 10u)
                ? swprintf(strBuf, ARRAYSIZE(strBuf), L"6.3")
                : swprintf(
                    strBuf,
                    ARRAYSIZE(strBuf),
                    L"%lu.%lu",
                    static_cast<unsigned long>(cfg.major),
                    static_cast<unsigned long>(cfg.minor)
                );
            if (written < 0)
                return false;
            *pRegType  = REG_SZ;
            *ppDataPtr = strBuf;
            *pDataSize = static_cast<ULONG>((written + 1) * sizeof(WCHAR));
            return true;
        }

        case SpoofValueKind::DisplayVersion:
            return setWideString(cfg.displayVersion, ARRAYSIZE(cfg.displayVersion));

        case SpoofValueKind::ReleaseId:
            if (cfg.releaseId[0] != L'\0')
                return setWideString(cfg.releaseId, ARRAYSIZE(cfg.releaseId));
            if (cfg.major >= 10u && cfg.build >= 19042u && cfg.displayVersion[0] != L'\0')
                return setWideString(L"2009", 4);
            return false;

        case SpoofValueKind::ProductName:
            return setWideString(cfg.productName, ARRAYSIZE(cfg.productName));

        case SpoofValueKind::EditionID:
            return setWideString(cfg.editionId, ARRAYSIZE(cfg.editionId));

        case SpoofValueKind::BuildLab:
        {
            const int written = swprintf(
                strBuf,
                ARRAYSIZE(strBuf),
                L"%lu.%ls.spoof.240101-1200",
                static_cast<unsigned long>(cfg.build),
                kBuildArchTag
            );
            if (written < 0)
                return false;
            *pRegType  = REG_SZ;
            *ppDataPtr = strBuf;
            *pDataSize = static_cast<ULONG>((written + 1) * sizeof(WCHAR));
            return true;
        }

        case SpoofValueKind::BuildLabEx:
        {
            const int written = swprintf(
                strBuf,
                ARRAYSIZE(strBuf),
                L"%lu.%lu.%ls.spoof.240101-1200",
                static_cast<unsigned long>(cfg.build),
                static_cast<unsigned long>(cfg.revision),
                kBuildArchTag
            );
            if (written < 0)
                return false;
            *pRegType  = REG_SZ;
            *ppDataPtr = strBuf;
            *pDataSize = static_cast<ULONG>((written + 1) * sizeof(WCHAR));
            return true;
        }

        default:
            return false;
        }
    }

    static NTSTATUS NTAPI NtQueryValueKey_hook(
        HANDLE keyHandle,
        PUNICODE_STRING valueName,
        ULONG keyValueInformationClass,
        PVOID keyValueInformation,
        ULONG length,
        PULONG resultLength
    )
    {
        const bool supportedClass =
            (keyValueInformationClass == kKeyValueFullInformation) ||
            (keyValueInformationClass == kKeyValuePartialInformation) ||
            (keyValueInformationClass == kKeyValueFullInformationAlign64) ||
            (keyValueInformationClass == kKeyValuePartialInformationAlign64);

        if (!supportedClass || !keyHandle || !resultLength || (length > 0u && !keyValueInformation))
        {
            return s_ntQueryValueKeyOrig(
                keyHandle, valueName, keyValueInformationClass,
                keyValueInformation, length, resultLength
            );
        }

        const SpoofValueMeta meta = MatchSpoofValueName(valueName);
        if (meta.kind == SpoofValueKind::None)
        {
            return s_ntQueryValueKeyOrig(
                keyHandle, valueName, keyValueInformationClass,
                keyValueInformation, length, resultLength
            );
        }

        RecursionGuard guard;
        if (guard.IsReentering())
        {
            return s_ntQueryValueKeyOrig(
                keyHandle, valueName, keyValueInformationClass,
                keyValueInformation, length, resultLength
            );
        }

        SpoofConfig cfg = {};
        if (!SpoofConfigStore::GetSnapshot(cfg) || !cfg.HasFlag(SpoofFlags::SpoofRegistry))
        {
            return s_ntQueryValueKeyOrig(
                keyHandle, valueName, keyValueInformationClass,
                keyValueInformation, length, resultLength
            );
        }

        DWORD dwordVal = 0;
        WCHAR strBuf[256] = {};
        ULONG regType = REG_NONE;
        const void* dataPtr = nullptr;
        ULONG dataSize = 0;

        if (!BuildSpoofedValuePayload(meta.kind, cfg, &dwordVal, strBuf, &regType, &dataPtr, &dataSize))
        {
            return s_ntQueryValueKeyOrig(
                keyHandle, valueName, keyValueInformationClass,
                keyValueInformation, length, resultLength
            );
        }

        if (!IsTargetCurrentVersionKey(keyHandle))
        {
            return s_ntQueryValueKeyOrig(
                keyHandle, valueName, keyValueInformationClass,
                keyValueInformation, length, resultLength
            );
        }

        return WriteSpoofedKeyValueInfo(
            keyValueInformationClass,
            keyValueInformation,
            length,
            resultLength,
            regType,
            meta.canonicalName,
            meta.canonicalNameBytes,
            dataPtr,
            dataSize
        );
    }

    static NTSTATUS NTAPI NtEnumerateValueKey_hook(
        HANDLE keyHandle,
        ULONG index,
        ULONG keyValueInformationClass,
        PVOID keyValueInformation,
        ULONG length,
        PULONG resultLength
    )
    {
        const NTSTATUS status = s_ntEnumerateValueKeyOrig(
            keyHandle, index, keyValueInformationClass,
            keyValueInformation, length, resultLength
        );

        if ((keyValueInformationClass != kKeyValueFullInformation &&
             keyValueInformationClass != kKeyValueFullInformationAlign64) ||
            (status != kStatusSuccess &&
             status != kStatusBufferOverflow &&
             status != kStatusBufferTooSmall) ||
            !keyHandle || !resultLength || (length > 0u && !keyValueInformation))
        {
            return status;
        }

        static constexpr ULONG kFullHeaderSize =
            static_cast<ULONG>(offsetof(KeyValueFullInfo, Name));

        SpoofValueMeta meta = { SpoofValueKind::None, nullptr, 0u };
        bool needNameProbe = false;

        if (status != kStatusBufferTooSmall && length >= kFullHeaderSize && keyValueInformation)
        {
            const auto* hdr = reinterpret_cast<const KeyValueFullInfo*>(keyValueInformation);
            if (!IsPossibleSpoofNameBytes(hdr->NameLength))
                return status;

            if (hdr->NameLength <= length - kFullHeaderSize)
            {
                meta = MatchSpoofValueNameBuffer(hdr->Name, hdr->NameLength);
                if (meta.kind == SpoofValueKind::None)
                    return status;
            }
            else
            {
                needNameProbe = true;
            }
        }
        else
        {
            needNameProbe = true;
        }

        RecursionGuard guard;
        if (guard.IsReentering())
            return status;

        SpoofConfig cfg = {};
        if (!SpoofConfigStore::GetSnapshot(cfg) || !cfg.HasFlag(SpoofFlags::SpoofRegistry))
            return status;

        if (needNameProbe)
        {
            alignas(8) BYTE basicBuf[128] = {};
            ULONG basicResultLen = 0;
            const NTSTATUS basicStatus = s_ntEnumerateValueKeyOrig(
                keyHandle,
                index,
                kKeyValueBasicInformation,
                basicBuf,
                sizeof(basicBuf),
                &basicResultLen
            );
            if (!NT_SUCCESS(basicStatus))
                return status;

            static constexpr ULONG kBasicHeaderSize =
                static_cast<ULONG>(offsetof(KeyValueBasicInfo, Name));
            const auto* basicHdr = reinterpret_cast<const KeyValueBasicInfo*>(basicBuf);
            if (basicHdr->NameLength == 0u || (basicHdr->NameLength & 1u) != 0u ||
                basicHdr->NameLength > sizeof(basicBuf) - kBasicHeaderSize)
            {
                return status;
            }

            meta = MatchSpoofValueNameBuffer(basicHdr->Name, basicHdr->NameLength);
            if (meta.kind == SpoofValueKind::None)
                return status;
        }

        DWORD dwordVal = 0;
        WCHAR strBuf[256] = {};
        ULONG regType = REG_NONE;
        const void* dataPtr = nullptr;
        ULONG dataSize = 0;

        if (!BuildSpoofedValuePayload(meta.kind, cfg, &dwordVal, strBuf, &regType, &dataPtr, &dataSize))
            return status;

        if (!IsTargetCurrentVersionKey(keyHandle))
            return status;

        return WriteSpoofedKeyValueInfo(
            keyValueInformationClass,
            keyValueInformation,
            length,
            resultLength,
            regType,
            meta.canonicalName,
            meta.canonicalNameBytes,
            dataPtr,
            dataSize
        );
    }
};

}
