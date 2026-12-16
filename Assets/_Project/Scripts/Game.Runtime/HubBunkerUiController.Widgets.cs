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
            if (string.Equals(itemId, "melee_crowbar", StringComparison.Ordinal)) return iconCrowbarTexture;
            if (string.Equals(itemId, "gun_pistol_9mm", StringComparison.Ordinal)) return iconPistolTexture;
            if (string.Equals(itemId, "ammo_9mm", StringComparison.Ordinal)) return iconAmmoTexture;
            if (string.Equals(itemId, "med_antidote", StringComparison.Ordinal)) return iconAntidoteTexture;
            if (string.Equals(itemId, "med_bandage", StringComparison.Ordinal)) return iconBandageTexture != null ? iconBandageTexture : iconMedkitTexture;
            if (string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal)) return iconMedkitTexture;
            if (string.Equals(itemId, "loot_canned_food", StringComparison.Ordinal)) return iconFoodTexture != null ? iconFoodTexture : iconScrapTexture;
            if (string.Equals(itemId, "loot_water_bottle", StringComparison.Ordinal)) return iconWaterTexture != null ? iconWaterTexture : iconScrapTexture;
            if (string.Equals(itemId, "loot_vehicle_parts", StringComparison.Ordinal)) return iconVehiclePartsTexture != null ? iconVehiclePartsTexture : iconScrapTexture;
            if (string.Equals(itemId, "loot_med_supplies", StringComparison.Ordinal)) return iconMedSuppliesTexture != null ? iconMedSuppliesTexture : iconMedkitTexture;
            if (string.Equals(itemId, "loot_scrap_metal", StringComparison.Ordinal)) return iconScrapTexture;

            return category switch
            {
                ItemCategory.MeleeWeapon => iconCrowbarTexture,
                ItemCategory.Firearm => iconPistolTexture,
                ItemCategory.Ammo => iconAmmoTexture,
                ItemCategory.Antidote => iconAntidoteTexture,
                ItemCategory.Medical => iconMedkitTexture,
                ItemCategory.Consumable => iconFoodTexture != null ? iconFoodTexture : iconScrapTexture,
                _ => iconScrapTexture
            };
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
                StashFilterCategory.Weapons => category == ItemCategory.MeleeWeapon || category == ItemCategory.Firearm,
                StashFilterCategory.Ammo => category == ItemCategory.Ammo,
                StashFilterCategory.Meds => isMed,
                StashFilterCategory.Loot => (category == ItemCategory.Loot || category == ItemCategory.Consumable) && !isMed,
                _ => true
            };
        }

        private static int EstimateGridCells(ItemCategory category, int quantity)
        {
            return category switch
            {
                ItemCategory.MeleeWeapon => quantity * 3,
                ItemCategory.Firearm => quantity * 2,
                ItemCategory.Ammo => Math.Max(1, (quantity + 23) / 24),
                ItemCategory.Antidote => quantity,
                _ => Math.Max(1, quantity)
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
                ItemCategory.Firearm => "9MM",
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
            SetVisible(fallbackLabel, texture == null);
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
