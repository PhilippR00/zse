using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Lazy one-time Resources loader and cache for the 62 ambient stinger, sector bed/stinger,
    /// survival/item/weapon foley, and UI feedback WAV clips under Resources/Audio/{Ambience,Foley,UI}/.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010-UAL0013 safe).
    /// </summary>
    public sealed class ZseFoleyAndUiClipLibrary
    {
        public const int ExpectedSectorBedClipCount = 6;
        public const int ExpectedSectorStingerVariantsPerSector = 3;
        public const int ExpectedSectorStingerClipCount = ExpectedSectorBedClipCount * ExpectedSectorStingerVariantsPerSector;
        public const int ExpectedTotalClipCount = 62;

        private bool _loaded;
        private int _loadedClipCount;

        // Ambience (12)
        private AudioClip[] _ambDayGustFoliage;
        private AudioClip[] _ambDayMetalRattle;
        private AudioClip[] _ambDayBranchCreak;
        private AudioClip[] _ambNightGateCreak;
        private AudioClip[] _ambNightDistantThud;
        private AudioClip[] _ambNightDraftHush;

        // Sector Ambience (6 Stereo Beds + 18 Sector Stingers = 24)
        private AudioClip[] _sectorAmbientBeds;
        private AudioClip[][] _sectorAmbientStingers;

        // Survival Foley (6)
        private AudioClip[] _heartbeatPulse;
        private AudioClip[] _breathHeavy;
        private AudioClip _breathHoldIn;
        private AudioClip _breathHoldOut;

        // Item-Use Foley (9)
        private AudioClip[] _useBandage;
        private AudioClip[] _useMedkit;
        private AudioClip _useAntidote;
        private AudioClip[] _useFood;
        private AudioClip[] _useDrink;

        // Weapon Foley (8)
        private AudioClip _weaponEquipLight;
        private AudioClip _weaponEquipHeavy;
        private AudioClip _reloadMagOut;
        private AudioClip _reloadMagIn;
        private AudioClip _reloadBoltRack;
        private AudioClip[] _reloadShotgunShell;
        private AudioClip _reloadShotgunPump;

        // UI Feedback (3)
        private AudioClip _uiClick;
        private AudioClip _uiConfirm;
        private AudioClip _uiError;

        public int ExpectedClipCount => ExpectedTotalClipCount;

        public int LoadedClipCount
        {
            get
            {
                EnsureLoaded();
                return _loadedClipCount;
            }
        }

        public bool HasAnyLoadedClips
        {
            get
            {
                EnsureLoaded();
                return _loadedClipCount > 0;
            }
        }

        public void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            int loaded = 0;

            _ambDayGustFoliage = LoadNumberedPair("Audio/Ambience/amb_day_gust_foliage", ref loaded);
            _ambDayMetalRattle = LoadNumberedPair("Audio/Ambience/amb_day_metal_rattle", ref loaded);
            _ambDayBranchCreak = LoadNumberedPair("Audio/Ambience/amb_day_branch_creak", ref loaded);
            _ambNightGateCreak = LoadNumberedPair("Audio/Ambience/amb_night_gate_creak", ref loaded);
            _ambNightDistantThud = LoadNumberedPair("Audio/Ambience/amb_night_distant_thud", ref loaded);
            _ambNightDraftHush = LoadNumberedPair("Audio/Ambience/amb_night_draft_hush", ref loaded);

            _sectorAmbientBeds = new AudioClip[ExpectedSectorBedClipCount];
            _sectorAmbientStingers = new AudioClip[ExpectedSectorBedClipCount][];
            for (int sectorIdx = 0; sectorIdx < ExpectedSectorBedClipCount; sectorIdx++)
            {
                string sectorNum = (sectorIdx + 1).ToString("00");
                _sectorAmbientBeds[sectorIdx] = LoadSingle($"Audio/Ambience/Sectors/bed_sector_{sectorNum}", ref loaded);

                var stingers = new AudioClip[ExpectedSectorStingerVariantsPerSector];
                for (int variantIdx = 0; variantIdx < ExpectedSectorStingerVariantsPerSector; variantIdx++)
                {
                    string variantNum = (variantIdx + 1).ToString("00");
                    stingers[variantIdx] = LoadSingle(
                        $"Audio/Ambience/Sectors/stinger_sector_{sectorNum}_{variantNum}",
                        ref loaded);
                }

                _sectorAmbientStingers[sectorIdx] = stingers;
            }

            _heartbeatPulse = LoadNumberedPair("Audio/Foley/heartbeat_pulse", ref loaded);
            _breathHeavy = LoadNumberedPair("Audio/Foley/breath_heavy", ref loaded);
            _breathHoldIn = LoadSingle("Audio/Foley/breath_hold_in", ref loaded);
            _breathHoldOut = LoadSingle("Audio/Foley/breath_hold_out", ref loaded);

            _useBandage = LoadNumberedPair("Audio/Foley/use_bandage", ref loaded);
            _useMedkit = LoadNumberedPair("Audio/Foley/use_medkit", ref loaded);
            _useAntidote = LoadSingle("Audio/Foley/use_antidote", ref loaded);
            _useFood = LoadNumberedPair("Audio/Foley/use_food", ref loaded);
            _useDrink = LoadNumberedPair("Audio/Foley/use_drink", ref loaded);

            _weaponEquipLight = LoadSingle("Audio/Foley/weapon_equip_light", ref loaded);
            _weaponEquipHeavy = LoadSingle("Audio/Foley/weapon_equip_heavy", ref loaded);
            _reloadMagOut = LoadSingle("Audio/Foley/reload_mag_out", ref loaded);
            _reloadMagIn = LoadSingle("Audio/Foley/reload_mag_in", ref loaded);
            _reloadBoltRack = LoadSingle("Audio/Foley/reload_bolt_rack", ref loaded);
            _reloadShotgunShell = LoadNumberedPair("Audio/Foley/reload_shotgun_shell", ref loaded);
            _reloadShotgunPump = LoadSingle("Audio/Foley/reload_shotgun_pump", ref loaded);

            _uiClick = LoadSingle("Audio/UI/ui_click", ref loaded);
            _uiConfirm = LoadSingle("Audio/UI/ui_confirm", ref loaded);
            _uiError = LoadSingle("Audio/UI/ui_error", ref loaded);

            _loadedClipCount = loaded;
        }

        public AudioClip GetAmbientStingerClip(AmbientStingerCategory category, int variantIndex)
        {
            EnsureLoaded();
            switch (category)
            {
                case AmbientStingerCategory.DayGustFoliage:
                    return PickVariant(_ambDayGustFoliage, variantIndex);
                case AmbientStingerCategory.DayMetalRattle:
                    return PickVariant(_ambDayMetalRattle, variantIndex);
                case AmbientStingerCategory.DayBranchCreak:
                    return PickVariant(_ambDayBranchCreak, variantIndex);
                case AmbientStingerCategory.NightGateCreak:
                    return PickVariant(_ambNightGateCreak, variantIndex);
                case AmbientStingerCategory.NightDistantThud:
                    return PickVariant(_ambNightDistantThud, variantIndex);
                case AmbientStingerCategory.NightDraftHush:
                    return PickVariant(_ambNightDraftHush, variantIndex);
                default:
                    return null;
            }
        }

        public AudioClip GetSectorAmbientBedClip(AmbientSectorProfile sector)
        {
            EnsureLoaded();
            if (_sectorAmbientBeds == null || _sectorAmbientBeds.Length == 0)
            {
                return null;
            }

            int slot = sector == AmbientSectorProfile.Generic ? 0 : ((int)sector - 1);
            if (slot < 0 || slot >= _sectorAmbientBeds.Length)
            {
                return null;
            }

            return _sectorAmbientBeds[slot];
        }

        public AudioClip GetSectorAmbientStingerClip(AmbientSectorProfile sector, int variantIndex)
        {
            EnsureLoaded();
            if (sector == AmbientSectorProfile.Generic || _sectorAmbientStingers == null)
            {
                return null;
            }

            int slot = (int)sector - 1;
            if (slot < 0 || slot >= _sectorAmbientStingers.Length)
            {
                return null;
            }

            AudioClip[] variants = _sectorAmbientStingers[slot];
            if (variants == null || variants.Length == 0)
            {
                return null;
            }

            int len = variants.Length;
            int idx = variantIndex % len;
            if (idx < 0)
            {
                idx += len;
            }

            return variants[idx];
        }

        public AudioClip GetHeartbeatClip(int variantIndex)
        {
            EnsureLoaded();
            return PickVariant(_heartbeatPulse, variantIndex);
        }

        public AudioClip GetHeavyBreathClip(int variantIndex)
        {
            EnsureLoaded();
            return PickVariant(_breathHeavy, variantIndex);
        }

        public AudioClip GetBreathHoldClip(bool inhale)
        {
            EnsureLoaded();
            return inhale ? _breathHoldIn : _breathHoldOut;
        }

        public AudioClip GetItemUseClip(ItemUseFoleyKind kind, int variantIndex)
        {
            EnsureLoaded();
            switch (kind)
            {
                case ItemUseFoleyKind.Bandage:
                    return PickVariant(_useBandage, variantIndex);
                case ItemUseFoleyKind.Medkit:
                    return PickVariant(_useMedkit, variantIndex);
                case ItemUseFoleyKind.Antidote:
                    return _useAntidote;
                case ItemUseFoleyKind.Food:
                    return PickVariant(_useFood, variantIndex);
                case ItemUseFoleyKind.Drink:
                    return PickVariant(_useDrink, variantIndex);
                default:
                    return null;
            }
        }

        public AudioClip GetWeaponEquipClip(bool heavy)
        {
            EnsureLoaded();
            return heavy ? _weaponEquipHeavy : _weaponEquipLight;
        }

        public AudioClip GetReloadStageClip(WeaponReloadFoleyStage stage, int variantIndex = 0)
        {
            EnsureLoaded();
            switch (stage)
            {
                case WeaponReloadFoleyStage.MagOut:
                    return _reloadMagOut;
                case WeaponReloadFoleyStage.MagIn:
                    return _reloadMagIn;
                case WeaponReloadFoleyStage.BoltRack:
                    return _reloadBoltRack;
                case WeaponReloadFoleyStage.ShotgunShell:
                    return PickVariant(_reloadShotgunShell, variantIndex);
                case WeaponReloadFoleyStage.ShotgunPump:
                    return _reloadShotgunPump;
                default:
                    return null;
            }
        }

        public AudioClip GetUiClickClip()
        {
            EnsureLoaded();
            return _uiClick;
        }

        public AudioClip GetUiConfirmClip()
        {
            EnsureLoaded();
            return _uiConfirm;
        }

        public AudioClip GetUiErrorClip()
        {
            EnsureLoaded();
            return _uiError;
        }

        private static AudioClip LoadSingle(string resourcePath, ref int loadedCount)
        {
            AudioClip clip = Resources.Load<AudioClip>(resourcePath);
            if (clip != null)
            {
                loadedCount++;
            }

            return clip;
        }

        private static AudioClip[] LoadNumberedPair(string baseResourcePath, ref int loadedCount)
        {
            AudioClip c1 = LoadSingle(baseResourcePath + "_01", ref loadedCount);
            AudioClip c2 = LoadSingle(baseResourcePath + "_02", ref loadedCount);

            if (c1 != null && c2 != null)
            {
                return new[] { c1, c2 };
            }

            if (c1 != null)
            {
                return new[] { c1 };
            }

            if (c2 != null)
            {
                return new[] { c2 };
            }

            return new AudioClip[0];
        }

        private static AudioClip PickVariant(AudioClip[] clips, int variantIndex)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            int len = clips.Length;
            int idx = variantIndex % len;
            if (idx < 0)
            {
                idx += len;
            }

            return clips[idx];
        }
    }
}
