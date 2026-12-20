using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public sealed partial class HubBunkerUiController
    {
        private Texture2D ResolveItemIcon(string itemId, ItemCategory category)
        {
            Texture2D serialized = itemId switch
            {
                "melee_crowbar" => iconCrowbarTexture,
                "melee_combat_knife" => iconCombatKnifeTexture,
                "melee_police_baton" => iconCrowbarTexture,
                "melee_machete" => iconCombatKnifeTexture,
                "melee_pipe_wrench" => iconCrowbarTexture,
                "melee_baseball_bat" => iconFireAxeTexture,
                "melee_fire_axe" => iconFireAxeTexture,
                "melee_sledgehammer" => iconFireAxeTexture,
                "gun_pistol_9mm" => iconPistolTexture,
                "gun_smg_9mm" => iconSmg9mmTexture,
                "gun_shotgun_12g" => iconShotgun12gTexture,
                "gun_carbine_556" => iconCarbine556Texture,
                "gun_dmr_sks" => iconCarbine556Texture,
                "gun_sniper_308" => iconCarbine556Texture,
                "ammo_9mm" => iconAmmoTexture,
                "ammo_12g" => iconAmmo12gTexture,
                "ammo_556" => iconAmmo556Texture,
                "ammo_762" => iconAmmo556Texture,
                "ammo_308" => iconAmmo556Texture,
                "mod_suppressor" => iconModSuppressorTexture,
                "mod_muzzle_brake" => iconModSuppressorTexture,
                "mod_red_dot" => iconModRedDotTexture,
                "mod_scope_3x" => iconModRedDotTexture,
                "mod_scope_6x" => iconModRedDotTexture,
                "mod_extended_mag" => iconModExtMagTexture,
                "mod_quick_mag" => iconModExtMagTexture,
                "mod_tactical_light" => iconModTacLightTexture,
                "mod_laser_sight" => iconModTacLightTexture,
                "mod_vertical_grip" => iconModTacLightTexture,
                "mod_bipod" => iconModTacLightTexture,
                "mod_tactical_stock" => iconModTacLightTexture,
                "med_antidote" => iconAntidoteTexture,
                "med_bandage" => iconBandageTexture,
                "loot_med_kit" => iconMedkitTexture,
                "loot_canned_food" => iconFoodTexture,
                "loot_water_bottle" => iconWaterTexture,
                "loot_vehicle_parts" => iconVehiclePartsTexture,
                "loot_med_supplies" => iconMedSuppliesTexture,
                "loot_scrap_metal" => iconScrapTexture,
                "loot_electronics" => iconScrapTexture,
                _ => null
            };

            return _iconLookup.Resolve(itemId, category, serialized);
        }

        private static bool IsMedicalItem(string itemId, ItemCategory category)
        {
            return category == ItemCategory.Antidote ||
                   category == ItemCategory.Medical ||
                   string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal) ||
                   string.Equals(itemId, "med_bandage", StringComparison.Ordinal);
        }

        private static bool MatchesStashFilter(string itemId, ItemCategory category, StashFilterCategory filter)
        {
            bool isMed = IsMedicalItem(itemId, category);
            return filter switch
            {
                StashFilterCategory.All => true,
                StashFilterCategory.Weapons => category == ItemCategory.MeleeWeapon
                    || category == ItemCategory.Firearm
                    || category == ItemCategory.WeaponAttachment,
                StashFilterCategory.Ammo => category == ItemCategory.Ammo,
                StashFilterCategory.Meds => isMed,
                StashFilterCategory.Loot => (category == ItemCategory.Loot || category == ItemCategory.Consumable) && !isMed,
                _ => true
            };
        }

        private static string GetStashCategoryClass(string itemId, ItemCategory category)
        {
            if (IsMedicalItem(itemId, category))
            {
                return "stash-cat-med";
            }

            return category switch
            {
                ItemCategory.MeleeWeapon => "stash-cat-weapon",
                ItemCategory.Firearm => "stash-cat-weapon",
                ItemCategory.WeaponAttachment => "stash-cat-weapon",
                ItemCategory.Ammo => "stash-cat-ammo",
                _ => "stash-cat-loot"
            };
        }

        private static string GetCategoryGermanLabel(string itemId, ItemCategory category)
        {
            if (string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal))
            {
                return "Feldmedizin";
            }

            return category switch
            {
                ItemCategory.MeleeWeapon => "Nahkampf",
                ItemCategory.Firearm => "Schusswaffe",
                ItemCategory.WeaponAttachment => "Waffen-Mod",
                ItemCategory.Ammo => "Munition",
                ItemCategory.Antidote => "Medizin / Antivirus",
                ItemCategory.Medical => "Feldmedizin",
                ItemCategory.Consumable => "Proviant",
                _ => "Versorgung / Loot"
            };
        }

        private static string GetCategoryShortTag(ItemCategory category)
        {
            return category switch
            {
                ItemCategory.MeleeWeapon => "NAH",
                ItemCategory.Firearm => "WAF",
                ItemCategory.WeaponAttachment => "MOD",
                ItemCategory.Ammo => "MUN",
                ItemCategory.Antidote => "MED",
                _ => "LOOT"
            };
        }

        private static string GetShortSectorLabel(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return string.Empty;
            }

            int ampIndex = displayName.IndexOf('&');
            if (ampIndex > 0)
            {
                return displayName.Substring(0, ampIndex).Trim();
            }

            return displayName.Trim();
        }

        private static void ApplyTimeOfDayButtonStyle(Button button, bool isNight)
        {
            if (button == null) return;
            button.RemoveFromClassList("toggle-day");
            button.RemoveFromClassList("toggle-night");
            button.AddToClassList(isNight ? "toggle-night" : "toggle-day");
            button.text = isNight ? "QUARANTÄNE-NACHT" : "SPÄTHERBST-TAG";
        }

        private static void UpdatePaperDollSlot(VisualElement slotBox, Label valueLabel, bool equipped, string activeText, string emptyText)
        {
            if (valueLabel != null)
            {
                valueLabel.text = equipped ? activeText : emptyText;
            }

            if (slotBox == null) return;
            slotBox.RemoveFromClassList("paperdoll-slot-active");
            slotBox.RemoveFromClassList("paperdoll-slot-inactive");
            slotBox.AddToClassList(equipped ? "paperdoll-slot-active" : "paperdoll-slot-inactive");
        }

        private static void UpdateToggle(Button button, bool isOn, bool available, string onText, string offText, string activeClass)
        {
            if (button == null)
            {
                return;
            }

            button.RemoveFromClassList(activeClass);
            if (!available)
            {
                button.text = "LEER";
                button.SetEnabled(false);
                return;
            }

            button.SetEnabled(true);
            if (isOn)
            {
                button.AddToClassList(activeClass);
                button.text = onText;
            }
            else
            {
                button.text = offText;
            }
        }

        private static void ApplyTexture(VisualElement target, Texture2D texture)
        {
            if (target == null)
            {
                return;
            }

            target.style.backgroundImage = texture != null
                ? new StyleBackground(texture)
                : StyleKeyword.None;
        }

        private static void ApplyTextureWithFallback(VisualElement target, Label fallbackLabel, Texture2D texture)
        {
            ApplyTexture(target, texture);
            bool hasTexture = texture != null;
            SetVisible(fallbackLabel, !hasTexture);
            if (fallbackLabel != null)
            {
                fallbackLabel.EnableInClassList("trader-portrait-fallback-hidden", hasTexture);
            }
        }

        private static void UpdateLevelBars(VisualElement barsContainer, int activeLevels, string activeClass)
        {
            if (barsContainer == null)
            {
                return;
            }

            int index = 0;
            foreach (VisualElement child in barsContainer.Children())
            {
                child.RemoveFromClassList("level-seg-on");
                child.RemoveFromClassList("level-seg-amber");
                if (index < activeLevels)
                {
                    child.AddToClassList(activeClass);
                }

                index++;
            }
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null)
            {
                return;
            }

            if (visible)
            {
                element.RemoveFromClassList("hidden");
            }
            else
            {
                element.AddToClassList("hidden");
            }
        }
    }
}
