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
                "melee_fire_axe" => iconFireAxeTexture,
                "gun_pistol_9mm" => iconPistolTexture,
                "gun_smg_9mm" => iconSmg9mmTexture,
                "gun_shotgun_12g" => iconShotgun12gTexture,
                "gun_carbine_556" => iconCarbine556Texture,
                "ammo_9mm" => iconAmmoTexture,
                "ammo_12g" => iconAmmo12gTexture,
                "ammo_556" => iconAmmo556Texture,
                "mod_suppressor" => iconModSuppressorTexture,
                "mod_red_dot" => iconModRedDotTexture,
                "mod_extended_mag" => iconModExtMagTexture,
                "mod_tactical_light" => iconModTacLightTexture,
                "med_antidote" => iconAntidoteTexture,
                "med_bandage" => iconBandageTexture,
                "loot_med_kit" => iconMedkitTexture,
                "loot_canned_food" => iconFoodTexture,
                "loot_water_bottle" => iconWaterTexture,
                "loot_vehicle_parts" => iconVehiclePartsTexture,
                "loot_med_supplies" => iconMedSuppliesTexture,
                "loot_scrap_metal" => iconScrapTexture,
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

        private sealed class ItemTooltipPayload
        {
            public bool CallbacksBound;
            public bool IsActive;
            public string ItemId;
            public int Quantity;
            public WeaponAttachmentFlags Attachments;
            public int? OverrideSellPriceTotal;
            public int? OverrideBuyPrice;
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<VisualElement, ItemTooltipPayload> _itemTooltips =
            new System.Runtime.CompilerServices.ConditionalWeakTable<VisualElement, ItemTooltipPayload>();
        private VisualElement _activeTooltipOwner;

        private void ClearItemTooltip(VisualElement target)
        {
            if (target == null)
            {
                return;
            }

            if (_itemTooltips.TryGetValue(target, out ItemTooltipPayload payload))
            {
                payload.IsActive = false;
                payload.ItemId = string.Empty;
                payload.Attachments = WeaponAttachmentFlags.None;
                payload.OverrideSellPriceTotal = null;
                payload.OverrideBuyPrice = null;
            }

            if (_activeTooltipOwner == target)
            {
                HideItemTooltip();
            }
        }

        private void RegisterItemTooltip(
            VisualElement target,
            string itemId,
            int quantity,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            int? overrideSellPriceTotal = null,
            int? overrideBuyPrice = null)
        {
            if (target == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(itemId))
            {
                ClearItemTooltip(target);
                return;
            }

            // Issue #201: Bind tooltip callbacks at most once per VisualElement and update payload in place
            // so persistent weapon drop slots never stack callbacks or show stale tooltips after weapon swaps/unequips.
            ItemTooltipPayload payload = _itemTooltips.GetOrCreateValue(target);
            payload.IsActive = true;
            payload.ItemId = itemId;
            payload.Quantity = Math.Max(1, quantity);
            payload.Attachments = attachments;
            payload.OverrideSellPriceTotal = overrideSellPriceTotal;
            payload.OverrideBuyPrice = overrideBuyPrice;

            if (payload.CallbacksBound)
            {
                return;
            }

            payload.CallbacksBound = true;
            target.RegisterCallback<PointerEnterEvent>(evt =>
            {
                if (_isDraggingHubItem || !payload.IsActive || string.IsNullOrWhiteSpace(payload.ItemId))
                {
                    return;
                }

                _activeTooltipOwner = target;
                ShowItemTooltip(
                    payload.ItemId,
                    payload.Quantity,
                    payload.Attachments,
                    evt.position,
                    payload.OverrideSellPriceTotal,
                    payload.OverrideBuyPrice);
            });
            target.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_isDraggingHubItem || !payload.IsActive)
                {
                    if (_activeTooltipOwner == target)
                    {
                        HideItemTooltip();
                    }
                    return;
                }

                if (_itemTooltip != null && !_itemTooltip.ClassListContains("hidden"))
                {
                    PositionItemTooltip(evt.position);
                }
            });
            target.RegisterCallback<PointerLeaveEvent>(_ => HideItemTooltip());
            target.RegisterCallback<PointerDownEvent>(_ => HideItemTooltip());
        }

        private void HideItemTooltip()
        {
            _activeTooltipOwner = null;
            if (_itemTooltip != null)
            {
                _itemTooltip.AddToClassList("hidden");
            }
        }

        private void ShowItemTooltip(
            string itemId,
            int quantity,
            WeaponAttachmentFlags attachments,
            Vector2 pointerPanelPos,
            int? overrideSellPriceTotal,
            int? overrideBuyPrice)
        {
            if (_itemTooltip == null || Root == null || string.IsNullOrWhiteSpace(itemId))
            {
                return;
            }

            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCfg = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();
            bool hasDef = iCfg.TryGetItem(itemId, out ItemDefinition def);
            ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;

            _itemTooltip.Clear();
            _itemTooltip.pickingMode = PickingMode.Ignore;

            string title = hasDef ? def.DisplayName : itemId;
            if (quantity > 1)
            {
                title = string.Format(CultureInfo.InvariantCulture, "{0} (×{1})", title, quantity);
            }
            var titleLbl = new Label(title) { pickingMode = PickingMode.Ignore };
            titleLbl.AddToClassList("hub-tooltip-title");
            _itemTooltip.Add(titleLbl);

            var subLbl = new Label(GetCategoryGermanLabel(itemId, cat).ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
            subLbl.AddToClassList("hub-tooltip-subtitle");
            _itemTooltip.Add(subLbl);

            AddTooltipDivider(_itemTooltip);

            float unitWeight = hasDef ? def.WeightKg : 0.25f;
            float attWeight = attachments != WeaponAttachmentFlags.None ? wCfg.GetAttachmentWeightKg(attachments, iCfg) : 0f;
            float totalWeight = (unitWeight * quantity) + attWeight;
            if (quantity > 1)
            {
                AddTooltipRow(_itemTooltip, "Gewicht", string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg ({1:0.00} kg/Stk.)", totalWeight, unitWeight));
            }
            else
            {
                AddTooltipRow(_itemTooltip, "Gewicht", string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", totalWeight));
            }

            if (overrideBuyPrice.HasValue)
            {
                AddTooltipRow(_itemTooltip, "Kaufpreis", string.Format(CultureInfo.InvariantCulture, "{0} CR", overrideBuyPrice.Value), "hub-tooltip-val-amber");
            }
            else if (overrideSellPriceTotal.HasValue)
            {
                int unitSell = quantity > 0 ? overrideSellPriceTotal.Value / quantity : overrideSellPriceTotal.Value;
                string sellStr = quantity > 1
                    ? string.Format(CultureInfo.InvariantCulture, "+{0} CR (+{1}/Stk.)", overrideSellPriceTotal.Value, unitSell)
                    : string.Format(CultureInfo.InvariantCulture, "+{0} CR", overrideSellPriceTotal.Value);
                AddTooltipRow(_itemTooltip, "Ankauf", sellStr, "hub-tooltip-val-green");
            }
            else if (hasDef)
            {
                AddTooltipRow(_itemTooltip, "Wert", string.Format(CultureInfo.InvariantCulture, "{0} CR", def.ValueCredits), "hub-tooltip-val-amber");
            }

            // Weapon stats
            if (wCfg.TryGetWeapon(itemId, out WeaponDefinition wDef))
            {
                WeaponStatsSnapshot stats = wCfg.BuildWeaponStatsSnapshot(wDef.WeaponId, attachments);
                AddTooltipDivider(_itemTooltip);
                if (wDef.Slot == ActiveWeaponSlot.Firearm)
                {
                    AddTooltipRow(_itemTooltip, "Kaliber", WeaponUiFormatter.GetCaliberLabel(wDef.AmmoItemId));
                    string dmg = stats.PelletCount > 1
                        ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", stats.Damage, stats.PelletCount)
                        : stats.Damage.ToString(CultureInfo.InvariantCulture);
                    AddTooltipRow(_itemTooltip, "Schaden", dmg);
                    AddTooltipRow(_itemTooltip, "Magazin", string.Format(CultureInfo.InvariantCulture, "{0} Schuss · {1:0.0} s", stats.MagazineCapacity, stats.ReloadSeconds));
                    AddTooltipRow(_itemTooltip, "Feuermodi", WeaponUiFormatter.FormatSupportedFireModesDe(stats.SupportedFireModes));
                    AddTooltipRow(_itemTooltip, "Lärmradius", string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.EffectiveNoiseRadius), stats.IsSuppressed ? "hub-tooltip-val-green" : null);
                    AddTooltipRow(_itemTooltip, "Eff. Reichw.", string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.EffectiveRangeMeters));
                    if (attachments != WeaponAttachmentFlags.None)
                    {
                        AddTooltipRow(_itemTooltip, "Mods", WeaponUiFormatter.FormatAttachmentBadgesSummary(attachments), "hub-tooltip-val-green");
                    }
                }
                else
                {
                    AddTooltipRow(_itemTooltip, "Schaden", stats.Damage.ToString(CultureInfo.InvariantCulture));
                    AddTooltipRow(_itemTooltip, "Reichweite", string.Format(CultureInfo.InvariantCulture, "{0:0.0} m", stats.RangeMeters));
                    AddTooltipRow(_itemTooltip, "Ziele / Schlag", stats.MeleeMaxTargets.ToString(CultureInfo.InvariantCulture));
                    AddTooltipRow(_itemTooltip, "Ausdauer", string.Format(CultureInfo.InvariantCulture, "{0:0}", stats.ArmStaminaCost));
                    AddTooltipRow(_itemTooltip, "Lärmradius", string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.EffectiveNoiseRadius), "hub-tooltip-val-green");
                }
            }
            // Attachment / Mod effects
            else if (cat == ItemCategory.WeaponAttachment && wCfg.TryGetAttachmentByItemId(itemId, out WeaponAttachmentDefinition attDef))
            {
                AddTooltipDivider(_itemTooltip);
                AddTooltipRow(_itemTooltip, "Slot", WeaponUiFormatter.GetSlotLabelDe(attDef.ModSlot));
                AddTooltipPctEffect(_itemTooltip, "Lärmradius", attDef.NoiseRadiusMultiplier, lowerIsBetter: true);
                AddTooltipPctEffect(_itemTooltip, "Rückstoß", attDef.RecoilMultiplier, lowerIsBetter: true);
                AddTooltipPctEffect(_itemTooltip, "Streuung (Hüfte)", attDef.SpreadHipMultiplier, lowerIsBetter: true);
                AddTooltipPctEffect(_itemTooltip, "Streuung (ADS)", attDef.SpreadAdsMultiplier, lowerIsBetter: true);
                AddTooltipPctEffect(_itemTooltip, "Nachladezeit", attDef.ReloadSecondsMultiplier, lowerIsBetter: true);
                AddTooltipPctEffect(_itemTooltip, "Bloom", attDef.BloomMultiplier, lowerIsBetter: true);
                AddTooltipPctEffect(_itemTooltip, "ADS-Tempo", attDef.AdsSpeedMultiplier, lowerIsBetter: false);
                AddTooltipPctEffect(_itemTooltip, "Mündungsgeschw.", attDef.MuzzleVelocityMultiplier, lowerIsBetter: false);
                if (attDef.ExtraMagazineRatio > 0.001f || attDef.ExtraMagazineMinBonus > 0)
                {
                    int magPct = Mathf.RoundToInt(attDef.ExtraMagazineRatio * 100f);
                    AddTooltipRow(_itemTooltip, "Magazin", string.Format(CultureInfo.InvariantCulture, "+{0}% (min. +{1})", magPct, attDef.ExtraMagazineMinBonus), "hub-tooltip-val-green");
                }
                if (attDef.AdsZoomFovDropDegrees > 0.5f)
                {
                    AddTooltipRow(_itemTooltip, "Optik", string.Format(CultureInfo.InvariantCulture, "-{0:0}° FOV-Zoom", attDef.AdsZoomFovDropDegrees), "hub-tooltip-val-amber");
                }
            }
            // Medical / Consumables effects
            else if (hasDef && (def.HealHp > 0 || def.StopsBleeding || def.CuresInfection || def.RestoreHunger > 0f || def.RestoreThirst > 0f))
            {
                AddTooltipDivider(_itemTooltip);
                if (def.HealHp > 0) AddTooltipRow(_itemTooltip, "Heilung", string.Format(CultureInfo.InvariantCulture, "+{0} HP", def.HealHp), "hub-tooltip-val-green");
                if (def.StopsBleeding) AddTooltipRow(_itemTooltip, "Blutung", "Stoppt Blutung", "hub-tooltip-val-green");
                if (def.CuresInfection) AddTooltipRow(_itemTooltip, "Infektion", "Heilt Infektion", "hub-tooltip-val-green");
                if (def.RestoreHunger > 0f) AddTooltipRow(_itemTooltip, "Hunger", string.Format(CultureInfo.InvariantCulture, "+{0:0}%", def.RestoreHunger), "hub-tooltip-val-green");
                if (def.RestoreThirst > 0f) AddTooltipRow(_itemTooltip, "Durst", string.Format(CultureInfo.InvariantCulture, "+{0:0}%", def.RestoreThirst), "hub-tooltip-val-green");
            }

            if (hasDef && !string.IsNullOrWhiteSpace(def.Description))
            {
                var descLbl = new Label(def.Description) { pickingMode = PickingMode.Ignore };
                descLbl.AddToClassList("hub-tooltip-desc");
                _itemTooltip.Add(descLbl);
            }

            _itemTooltip.RemoveFromClassList("hidden");
            PositionItemTooltip(pointerPanelPos);
        }

        private Vector2 _lastTooltipPointerPos;
        private bool _tooltipGeometryHooked;

        private void HandleTooltipGeometryChanged(GeometryChangedEvent evt)
        {
            if (_itemTooltip == null || _itemTooltip.ClassListContains("hidden"))
            {
                return;
            }

            if (Mathf.Abs(evt.newRect.width - evt.oldRect.width) <= 0.5f &&
                Mathf.Abs(evt.newRect.height - evt.oldRect.height) <= 0.5f)
            {
                return;
            }

            PositionItemTooltip(_lastTooltipPointerPos);
        }

        private void PositionItemTooltip(Vector2 pointerPanelPos)
        {
            _lastTooltipPointerPos = pointerPanelPos;
            if (_itemTooltip == null || Root == null)
            {
                return;
            }

            if (!_tooltipGeometryHooked)
            {
                _itemTooltip.RegisterCallback<GeometryChangedEvent>(HandleTooltipGeometryChanged);
                _tooltipGeometryHooked = true;
            }

            Rect rootRect = Root.worldBound;
            if (rootRect.width <= 1f || rootRect.height <= 1f)
            {
                return;
            }

            float tw = _itemTooltip.resolvedStyle.width;
            float th = _itemTooltip.resolvedStyle.height;
            if (float.IsNaN(tw) || tw < 40f) tw = 260f;
            if (float.IsNaN(th) || th < 30f) th = 140f;

            float lx = (pointerPanelPos.x - rootRect.xMin) + 16f;
            float ly = (pointerPanelPos.y - rootRect.yMin) + 16f;

            if (lx + tw > rootRect.width - 12f)
            {
                lx = (pointerPanelPos.x - rootRect.xMin) - tw - 14f;
            }

            if (ly + th > rootRect.height - 12f)
            {
                ly = (pointerPanelPos.y - rootRect.yMin) - th - 14f;
            }

            _itemTooltip.style.left = Mathf.Clamp(lx, 8f, Mathf.Max(8f, rootRect.width - tw - 8f));
            _itemTooltip.style.top = Mathf.Clamp(ly, 8f, Mathf.Max(8f, rootRect.height - th - 8f));
        }

        private static void AddTooltipDivider(VisualElement parent)
        {
            var div = new VisualElement { pickingMode = PickingMode.Ignore };
            div.AddToClassList("hub-tooltip-divider");
            parent.Add(div);
        }

        private static void AddTooltipRow(VisualElement parent, string key, string value, string valueClass = null)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("hub-tooltip-row");
            var k = new Label(key) { pickingMode = PickingMode.Ignore };
            k.AddToClassList("hub-tooltip-key");
            var v = new Label(value) { pickingMode = PickingMode.Ignore };
            v.AddToClassList("hub-tooltip-val");
            if (!string.IsNullOrEmpty(valueClass))
            {
                v.AddToClassList(valueClass);
            }
            row.Add(k);
            row.Add(v);
            parent.Add(row);
        }

        private static void AddTooltipPctEffect(VisualElement parent, string label, float multiplier, bool lowerIsBetter)
        {
            float delta = multiplier - 1.0f;
            if (Mathf.Abs(delta) < 0.005f)
            {
                return;
            }

            int pct = Mathf.RoundToInt(delta * 100f);
            string text = pct > 0
                ? string.Format(CultureInfo.InvariantCulture, "+{0}%", pct)
                : string.Format(CultureInfo.InvariantCulture, "{0}%", pct);
            bool good = lowerIsBetter ? pct < 0 : pct > 0;
            AddTooltipRow(parent, label, text, good ? "hub-tooltip-val-green" : "hub-tooltip-val-amber");
        }
    }
}
