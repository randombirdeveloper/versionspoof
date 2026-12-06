#pragma once

#include "SpoofConfig.hpp"
#include <type_traits>

namespace vspoof {

enum class HookOperation : uint32_t {
    Apply = 1,
    Query = 2,
    Deactivate = 3,
    ApplyEnvironment = 4,
    ShutdownWorker = 5
};

struct HookControlRequest {
    uint32_t size;
    uint32_t version;
    HookOperation operation;
    uint32_t error;
    uint32_t active;
    uint32_t configuredFlags;
    uint32_t leaseMilliseconds;
    SpoofConfig config;
};

static_assert(sizeof(SpoofConfig) == 5992);
static_assert(sizeof(HookControlRequest) == 6020);
static_assert(offsetof(HookControlRequest, config) == 28);
static_assert(std::is_trivially_copyable_v<HookControlRequest>);

inline bool ValidateControlConfig(const SpoofConfig& cfg) noexcept
{
    const auto terminated = [](const auto& value) noexcept {
        return wcsnlen(value, ARRAYSIZE(value)) < ARRAYSIZE(value);
    };
    const bool commonValid = cfg.active && (cfg.flags & ~63u) == 0u &&
        terminated(cfg.displayVersion) && terminated(cfg.releaseId) &&
        terminated(cfg.productName) && terminated(cfg.editionId) &&
        terminated(cfg.extraSystemFiles) && terminated(cfg.hook64Path) &&
        terminated(cfg.hook32Path) && terminated(cfg.helper64Path) &&
        terminated(cfg.helper32Path);
    if (!commonValid)
        return false;
    if (cfg.HasFlag(SpoofFlags::MonitorChildrenOnly))
        return true;
    return cfg.major > 0u && cfg.major <= 99u &&
        cfg.minor <= 99u && cfg.build > 0u && cfg.build <= 65535u &&
        cfg.servicePack <= 99u;
}

}
