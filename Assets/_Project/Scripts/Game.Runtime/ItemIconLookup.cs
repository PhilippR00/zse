using System;
using System.Collections.Generic;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Instance-cached Resources icon resolver shared by Hub and Raid UI controllers.
    /// Avoids static readonly reference fields per Unity 6.7 LTS UAL0010/UAL0013 guardrails.
    /// </summary>
    public sealed class ItemIconLookup
    {
        private readonly Dictionary<string, Texture2D> _resourceCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        public Texture2D Resolve(string itemId, ItemCategory category, Texture2D serializedFallback = null)
        {
            string resourceName = GetIconResourceName(itemId, category);
            if (!string.IsNullOrEmpty(resourceName))
            {
                if (_resourceCache.TryGetValue(resourceName, out Texture2D cached))
                {
                    if (cached != null)
                    {
                        return cached;
                    }
                }
                else
                {
                    Texture2D loaded = Resources.Load<Texture2D>("UI/Icons/" + resourceName);
                    _resourceCache[resourceName] = loaded;
                    if (loaded != null)
                    {
                        return loaded;
                    }
                }
            }

            return serializedFallback;
        }

        public static string GetIconResourceName(string itemId, ItemCategory category)
        {
            switch (itemId)
            {
                case "melee_crowbar": return "T_UI_Icon_Crowbar";
                case "melee_combat_knife": return "T_UI_Icon_CombatKnife";
                case "melee_police_baton": return "T_UI_Icon_PoliceBaton";
                case "melee_machete": return "T_UI_Icon_Machete";
                case "melee_pipe_wrench": return "T_UI_Icon_PipeWrench";
                case "melee_baseball_bat": return "T_UI_Icon_BaseballBat";
                case "melee_fire_axe": return "T_UI_Icon_FireAxe";
                case "melee_sledgehammer": return "T_UI_Icon_Sledgehammer";
                case "gun_pistol_9mm": return "T_UI_Icon_Pistol";
                case "gun_smg_9mm": return "T_UI_Icon_Smg9mm";
                case "gun_shotgun_12g": return "T_UI_Icon_Shotgun12g";
                case "gun_carbine_556": return "T_UI_Icon_Carbine556";
                case "gun_dmr_sks": return "T_UI_Icon_DmrSks";
                case "gun_sniper_308": return "T_UI_Icon_Sniper308";
                case "ammo_9mm": return "T_UI_Icon_Ammo";
                case "ammo_12g": return "T_UI_Icon_Ammo12g";
                case "ammo_556": return "T_UI_Icon_Ammo556";
                case "ammo_762": return "T_UI_Icon_Ammo762";
                case "ammo_308": return "T_UI_Icon_Ammo308";
                case "mod_suppressor": return "T_UI_Icon_ModSuppressor";
                case "mod_muzzle_brake": return "T_UI_Icon_ModMuzzleBrake";
                case "mod_red_dot": return "T_UI_Icon_ModRedDot";
                case "mod_scope_3x": return "T_UI_Icon_ModScope3x";
                case "mod_scope_6x": return "T_UI_Icon_ModScope6x";
                case "mod_extended_mag": return "T_UI_Icon_ModExtMag";
                case "mod_quick_mag": return "T_UI_Icon_ModQuickMag";
                case "mod_tactical_light": return "T_UI_Icon_ModTacLight";
                case "mod_laser_sight": return "T_UI_Icon_ModLaserSight";
                case "mod_vertical_grip": return "T_UI_Icon_ModVerticalGrip";
                case "mod_bipod": return "T_UI_Icon_ModBipod";
                case "mod_tactical_stock": return "T_UI_Icon_ModTacticalStock";
                case "med_antidote": return "T_UI_Icon_Antidote";
                case "med_bandage": return "T_UI_Icon_Bandage";
                case "loot_med_kit": return "T_UI_Icon_Medkit";
                case "loot_canned_food": return "T_UI_Icon_Food";
                case "loot_water_bottle": return "T_UI_Icon_Water";
                case "loot_vehicle_parts": return "T_UI_Icon_VehicleParts";
                case "loot_med_supplies": return "T_UI_Icon_MedSupplies";
                case "loot_scrap_metal": return "T_UI_Icon_Scrap";
                case "loot_electronics": return "T_UI_Icon_Electronics";
                case "loot_fuel_canister": return "T_UI_Icon_FuelCanister";
                case "key_raider_outpost": return "T_UI_Icon_Key_RaiderOutpost";
            }

            return category switch
            {
                ItemCategory.MeleeWeapon => "T_UI_Icon_Crowbar",
                ItemCategory.Firearm => "T_UI_Icon_Pistol",
                ItemCategory.Ammo => "T_UI_Icon_Ammo",
                ItemCategory.WeaponAttachment => "T_UI_Icon_ModSuppressor",
                ItemCategory.Antidote => "T_UI_Icon_Antidote",
                ItemCategory.Medical => "T_UI_Icon_Medkit",
                ItemCategory.Consumable => "T_UI_Icon_Food",
                _ => "T_UI_Icon_Scrap"
            };
        }
    }
}
