using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Loads text-first JSON configuration into validated <see cref="BootstrapSessionConfig"/> instances.
    /// </summary>
    public static class BootstrapConfigLoader
    {
        public static BootstrapSessionConfig LoadOrDefault(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return BootstrapSessionConfig.Default();
            }

            try
            {
                BootstrapConfigData data = JsonUtility.FromJson<BootstrapConfigData>(configAsset.text);
                if (data == null)
                {
                    return BootstrapSessionConfig.Default();
                }

                return BootstrapSessionConfig.FromData(data);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse bootstrap config JSON; falling back to defaults. {ex.Message}");
                return BootstrapSessionConfig.Default();
            }
        }
    }
}
