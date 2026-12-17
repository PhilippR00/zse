using System;
using System.Collections.Generic;
using System.Globalization;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Shared presentation formatting helpers for weapons, calibers, attachments, and noise profiles.
    /// Keeps Hub modding UI and Raid HUD labels consistent without duplicating mapping tables.
    /// </summary>
    public static class WeaponUiFormatter
    {
        public static string GetCaliberLabel(string ammoItemId)
        {
            return ammoItemId switch
            {
                "ammo_12g" => "12G",
                "ammo_556" => "5.56mm",
                "ammo_9mm" => "9mm",
                _ => "—"
            };
        }

        public static string GetWeaponDisplayName(string weaponId, ItemsAndLoadoutsConfig itemsConfig = null)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return "Unbewaffnet";
            }

            if (itemsConfig != null && itemsConfig.TryGetItem(weaponId, out ItemDefinition def))
            {
                return def.DisplayName;
            }

            return weaponId switch
            {
                "melee_crowbar" => "Brechstange",
                "melee_combat_knife" => "Kampfmesser",
                "melee_fire_axe" => "Feuerwehr-Axt",
                "gun_pistol_9mm" => "9mm Pistole",
                "gun_smg_9mm" => "9mm Maschinenpistole",
                "gun_shotgun_12g" => "12G Schrotflinte",
                "gun_carbine_556" => "5.56mm Einsatzkarabiner",
                _ => weaponId
            };
        }

        public static string GetSlotLabelDe(WeaponModSlot slot)
        {
            return slot switch
            {
                WeaponModSlot.Muzzle => "MÜNDUNG",
                WeaponModSlot.Optic => "OPTIK",
                WeaponModSlot.Magazine => "MAGAZIN",
                WeaponModSlot.Rail => "SCHIENE",
                _ => "MOD"
            };
        }

        public static string GetAttachmentBadgeTag(WeaponAttachmentFlags flag)
        {
            return flag switch
            {
                WeaponAttachmentFlags.Suppressor => "[SD]",
                WeaponAttachmentFlags.Optic => "[OPT]",
                WeaponAttachmentFlags.ExtendedMagazine => "[MAG]",
                WeaponAttachmentFlags.TacticalLight => "[LGT]",
                _ => string.Empty
            };
        }

        public static string GetAttachmentModItemId(WeaponAttachmentFlags flag)
        {
            return flag switch
            {
                WeaponAttachmentFlags.Suppressor => "mod_suppressor",
                WeaponAttachmentFlags.Optic => "mod_red_dot",
                WeaponAttachmentFlags.ExtendedMagazine => "mod_extended_mag",
                WeaponAttachmentFlags.TacticalLight => "mod_tactical_light",
                _ => string.Empty
            };
        }

        public static WeaponAttachmentFlags GetFlagForSlot(WeaponModSlot slot)
        {
            return slot switch
            {
                WeaponModSlot.Muzzle => WeaponAttachmentFlags.Suppressor,
                WeaponModSlot.Optic => WeaponAttachmentFlags.Optic,
                WeaponModSlot.Magazine => WeaponAttachmentFlags.ExtendedMagazine,
                WeaponModSlot.Rail => WeaponAttachmentFlags.TacticalLight,
                _ => WeaponAttachmentFlags.None
            };
        }

        public static string FormatAttachmentBadgesSummary(WeaponAttachmentFlags flags)
        {
            if (flags == WeaponAttachmentFlags.None)
            {
                return "SERIE";
            }

            var tags = new List<string>(4);
            if ((flags & WeaponAttachmentFlags.Suppressor) != 0) tags.Add("[SD]");
            if ((flags & WeaponAttachmentFlags.Optic) != 0) tags.Add("[OPT]");
            if ((flags & WeaponAttachmentFlags.ExtendedMagazine) != 0) tags.Add("[MAG]");
            if ((flags & WeaponAttachmentFlags.TacticalLight) != 0) tags.Add("[LGT]");
            return string.Join(" ", tags);
        }

        /// <summary>
        /// Issue #20: Formats Co-op lobby active loadout strictly as two stacked lines:
        /// Line 1 = Melee weapon, Line 2 = Firearm + mounted attachment tags (no ammo/extras).
        /// </summary>
        public static string FormatCoopWeaponsLoadoutSummary(
            bool takeMelee,
            string meleeWeaponId,
            bool takeFirearm,
            string firearmWeaponId,
            WeaponAttachmentFlags firearmAttachments,
            ItemsAndLoadoutsConfig itemsConfig = null)
        {
            string meleeLine = takeMelee && !string.IsNullOrWhiteSpace(meleeWeaponId)
                ? GetWeaponDisplayName(meleeWeaponId, itemsConfig)
                : "Keine Nahkampfwaffe";

            string firearmLine;
            if (takeFirearm && !string.IsNullOrWhiteSpace(firearmWeaponId))
            {
                string gunName = GetWeaponDisplayName(firearmWeaponId, itemsConfig);
                string modTags = FormatAttachmentBadgesSummary(firearmAttachments);
                firearmLine = firearmAttachments != WeaponAttachmentFlags.None
                    ? $"{gunName} {modTags}"
                    : gunName;
            }
            else
            {
                firearmLine = "Keine Fernkampfwaffe";
            }

            return $"{meleeLine}\n{firearmLine}";
        }

        public static string FormatNoiseProfileDe(WeaponStatsSnapshot snapshot, out bool isStealth)
        {
            if (snapshot.Slot == ActiveWeaponSlot.Melee)
            {
                isStealth = true;
                return string.Format(CultureInfo.InvariantCulture, "LEISE · {0:0} m", snapshot.EffectiveNoiseRadius);
            }

            if (snapshot.IsSuppressed || snapshot.EffectiveNoiseRadius <= 20f)
            {
                isStealth = true;
                return string.Format(CultureInfo.InvariantCulture, "LEISE · {0:0} m", snapshot.EffectiveNoiseRadius);
            }

            isStealth = false;
            return string.Format(CultureInfo.InvariantCulture, "LAUT · {0:0} m", snapshot.EffectiveNoiseRadius);
        }
    }
}
