using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Lazy one-time Resources loader and cache for the 177-clip organic zombie vocal, footstep, and foley WAV bank.
    /// Zero MonoBehaviour overhead, zero runtime allocations per step/vocal, and zero static mutable/reference state (UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class ZseAudioClipLibrary
    {
        public const int ExpectedTotalClipCount = 177;
        private const int SurfaceCount = 4;
        private const int GaitBankCount = 5;

        private readonly AudioClip[] _emptyClips = new AudioClip[0];

        private bool _loaded;
        private int _loadedClipCount;

        // Footsteps: [surface * GaitBankCount + gait]
        // Surface order: 0=ConcreteAsphalt, 1=Wood, 2=DirtFoliage, 3=Metal
        // Gait order:    0=boot_walk, 1=boot_run, 2=shuffle, 3=heavy_stomp, 4=crawl_scrape
        private AudioClip[][] _footsteps;
        private AudioClip[] _riotGearRattle;
        private AudioClip[] _bodyFall;

        // Walker
        private AudioClip[] _walkerIdle;
        private AudioClip[] _walkerInvestigate;
        private AudioClip[] _walkerAggro;
        private AudioClip[] _walkerChase;
        private AudioClip[] _walkerAttack;
        private AudioClip[] _walkerPain;
        private AudioClip[] _walkerDeath;

        // Runner
        private AudioClip[] _runnerIdle;
        private AudioClip[] _runnerAggro;
        private AudioClip[] _runnerChasePant;
        private AudioClip[] _runnerAttack;
        private AudioClip[] _runnerPain;
        private AudioClip[] _runnerDeath;

        // Howler
        private AudioClip[] _howlerIdleWhimper;
        private AudioClip[] _howlerWindup;
        private AudioClip[] _howlerScream;
        private AudioClip[] _howlerPain;
        private AudioClip[] _howlerDeath;

        // Riot
        private AudioClip[] _riotIdle;
        private AudioClip[] _riotAggro;
        private AudioClip[] _riotChase;
        private AudioClip[] _riotAttack;
        private AudioClip[] _riotPain;
        private AudioClip[] _riotDeath;

        // Crawler
        private AudioClip[] _crawlerIdleHiss;
        private AudioClip[] _crawlerAmbushAggro;
        private AudioClip[] _crawlerAttack;
        private AudioClip[] _crawlerPain;
        private AudioClip[] _crawlerDeath;

        // Bruiser
        private AudioClip[] _bruiserIdle;
        private AudioClip[] _bruiserAggro;
        private AudioClip[] _bruiserChargeRoar;
        private AudioClip[] _bruiserAttack;
        private AudioClip[] _bruiserPain;
        private AudioClip[] _bruiserDeath;

        // Ambient
        private AudioClip[] _ambientFeeder;
        private AudioClip[] _ambientSleeperWake;
        private AudioClip[] _ambientDoorKnock;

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

        public AudioClip[] RiotGearRattleClips
        {
            get
            {
                EnsureLoaded();
                return _riotGearRattle ?? _emptyClips;
            }
        }

        public AudioClip[] BodyFallClips
        {
            get
            {
                EnsureLoaded();
                return _bodyFall ?? _emptyClips;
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

            _footsteps = new AudioClip[SurfaceCount * GaitBankCount][];
            for (int s = 0; s < SurfaceCount; s++)
            {
                string surfaceName = GetSurfaceFolderName(s);
                for (int g = 0; g < GaitBankCount; g++)
                {
                    string prefix = GetGaitPrefixName(g);
                    _footsteps[(s * GaitBankCount) + g] = LoadBank($"Audio/Footsteps/{surfaceName}", prefix, 4, ref loaded);
                }
            }

            _riotGearRattle = LoadBank("Audio/Footsteps/Foley", "riot_gear_rattle", 3, ref loaded);
            _bodyFall = LoadBank("Audio/Footsteps/Foley", "body_fall", 3, ref loaded);

            _walkerIdle = LoadBank("Audio/Zombies/Walker", "idle", 4, ref loaded);
            _walkerInvestigate = LoadBank("Audio/Zombies/Walker", "investigate", 2, ref loaded);
            _walkerAggro = LoadBank("Audio/Zombies/Walker", "aggro", 3, ref loaded);
            _walkerChase = LoadBank("Audio/Zombies/Walker", "chase", 3, ref loaded);
            _walkerAttack = LoadBank("Audio/Zombies/Walker", "attack", 3, ref loaded);
            _walkerPain = LoadBank("Audio/Zombies/Walker", "pain", 3, ref loaded);
            _walkerDeath = LoadBank("Audio/Zombies/Walker", "death", 3, ref loaded);

            _runnerIdle = LoadBank("Audio/Zombies/Runner", "idle", 2, ref loaded);
            _runnerAggro = LoadBank("Audio/Zombies/Runner", "aggro", 3, ref loaded);
            _runnerChasePant = LoadBank("Audio/Zombies/Runner", "chase_pant", 3, ref loaded);
            _runnerAttack = LoadBank("Audio/Zombies/Runner", "attack", 3, ref loaded);
            _runnerPain = LoadBank("Audio/Zombies/Runner", "pain", 2, ref loaded);
            _runnerDeath = LoadBank("Audio/Zombies/Runner", "death", 2, ref loaded);

            _howlerIdleWhimper = LoadBank("Audio/Zombies/Howler", "idle_whimper", 2, ref loaded);
            _howlerWindup = LoadBank("Audio/Zombies/Howler", "windup", 2, ref loaded);
            _howlerScream = LoadBank("Audio/Zombies/Howler", "scream", 2, ref loaded);
            _howlerPain = LoadBank("Audio/Zombies/Howler", "pain", 2, ref loaded);
            _howlerDeath = LoadBank("Audio/Zombies/Howler", "death", 2, ref loaded);

            _riotIdle = LoadBank("Audio/Zombies/Riot", "idle", 3, ref loaded);
            _riotAggro = LoadBank("Audio/Zombies/Riot", "aggro", 2, ref loaded);
            _riotChase = LoadBank("Audio/Zombies/Riot", "chase", 2, ref loaded);
            _riotAttack = LoadBank("Audio/Zombies/Riot", "attack", 2, ref loaded);
            _riotPain = LoadBank("Audio/Zombies/Riot", "pain", 2, ref loaded);
            _riotDeath = LoadBank("Audio/Zombies/Riot", "death", 2, ref loaded);

            _crawlerIdleHiss = LoadBank("Audio/Zombies/Crawler", "idle_hiss", 3, ref loaded);
            _crawlerAmbushAggro = LoadBank("Audio/Zombies/Crawler", "ambush_aggro", 2, ref loaded);
            _crawlerAttack = LoadBank("Audio/Zombies/Crawler", "attack", 2, ref loaded);
            _crawlerPain = LoadBank("Audio/Zombies/Crawler", "pain", 2, ref loaded);
            _crawlerDeath = LoadBank("Audio/Zombies/Crawler", "death", 2, ref loaded);

            _bruiserIdle = LoadBank("Audio/Zombies/Bruiser", "idle", 3, ref loaded);
            _bruiserAggro = LoadBank("Audio/Zombies/Bruiser", "aggro", 2, ref loaded);
            _bruiserChargeRoar = LoadBank("Audio/Zombies/Bruiser", "charge_roar", 2, ref loaded);
            _bruiserAttack = LoadBank("Audio/Zombies/Bruiser", "attack", 2, ref loaded);
            _bruiserPain = LoadBank("Audio/Zombies/Bruiser", "pain", 2, ref loaded);
            _bruiserDeath = LoadBank("Audio/Zombies/Bruiser", "death", 2, ref loaded);

            _ambientFeeder = LoadBank("Audio/Zombies/Ambient", "feeder", 3, ref loaded);
            _ambientSleeperWake = LoadBank("Audio/Zombies/Ambient", "sleeper_wake", 2, ref loaded);
            _ambientDoorKnock = LoadBank("Audio/Zombies/Ambient", "door_knock", 3, ref loaded);

            _loadedClipCount = loaded;
        }

        public AudioClip[] GetZombieVocalClips(EnemyArchetype archetype, ZombieVocalKind kind)
        {
            EnsureLoaded();

            switch (kind)
            {
                case ZombieVocalKind.Feeder:
                    return FirstNonEmpty(_ambientFeeder, _walkerIdle);
                case ZombieVocalKind.SleeperWake:
                    return FirstNonEmpty(_ambientSleeperWake, GetArchetypeAggro(archetype), _walkerAggro);
                case ZombieVocalKind.DoorKnock:
                    return FirstNonEmpty(_ambientDoorKnock, _walkerIdle);
                case ZombieVocalKind.HowlerWindup:
                    return FirstNonEmpty(_howlerWindup, _howlerIdleWhimper, _walkerIdle);
                case ZombieVocalKind.HowlerScream:
                    return FirstNonEmpty(_howlerScream, _howlerWindup, _walkerAggro);
                case ZombieVocalKind.BruiserRoar:
                    return FirstNonEmpty(_bruiserChargeRoar, _bruiserAggro, _walkerAggro);
            }

            switch (archetype)
            {
                case EnemyArchetype.Runner:
                    switch (kind)
                    {
                        case ZombieVocalKind.Idle: return FirstNonEmpty(_runnerIdle, _walkerIdle);
                        case ZombieVocalKind.Investigate: return FirstNonEmpty(_walkerInvestigate, _runnerIdle, _walkerIdle);
                        case ZombieVocalKind.Aggro: return FirstNonEmpty(_runnerAggro, _walkerAggro);
                        case ZombieVocalKind.Chase: return FirstNonEmpty(_runnerChasePant, _runnerAggro, _walkerChase);
                        case ZombieVocalKind.Attack: return FirstNonEmpty(_runnerAttack, _walkerAttack);
                        case ZombieVocalKind.Pain: return FirstNonEmpty(_runnerPain, _walkerPain);
                        case ZombieVocalKind.Death: return FirstNonEmpty(_runnerDeath, _walkerDeath);
                    }
                    break;

                case EnemyArchetype.Howler:
                    switch (kind)
                    {
                        case ZombieVocalKind.Idle: return FirstNonEmpty(_howlerIdleWhimper, _walkerIdle);
                        case ZombieVocalKind.Investigate: return FirstNonEmpty(_walkerInvestigate, _howlerIdleWhimper, _walkerIdle);
                        case ZombieVocalKind.Aggro: return FirstNonEmpty(_howlerWindup, _howlerScream, _walkerAggro);
                        case ZombieVocalKind.Chase: return FirstNonEmpty(_howlerIdleWhimper, _walkerChase, _walkerIdle);
                        case ZombieVocalKind.Attack: return FirstNonEmpty(_howlerScream, _walkerAttack);
                        case ZombieVocalKind.Pain: return FirstNonEmpty(_howlerPain, _walkerPain);
                        case ZombieVocalKind.Death: return FirstNonEmpty(_howlerDeath, _walkerDeath);
                    }
                    break;

                case EnemyArchetype.Riot:
                    switch (kind)
                    {
                        case ZombieVocalKind.Idle: return FirstNonEmpty(_riotIdle, _walkerIdle);
                        case ZombieVocalKind.Investigate: return FirstNonEmpty(_walkerInvestigate, _riotIdle, _walkerIdle);
                        case ZombieVocalKind.Aggro: return FirstNonEmpty(_riotAggro, _walkerAggro);
                        case ZombieVocalKind.Chase: return FirstNonEmpty(_riotChase, _riotAggro, _walkerChase);
                        case ZombieVocalKind.Attack: return FirstNonEmpty(_riotAttack, _walkerAttack);
                        case ZombieVocalKind.Pain: return FirstNonEmpty(_riotPain, _walkerPain);
                        case ZombieVocalKind.Death: return FirstNonEmpty(_riotDeath, _walkerDeath);
                    }
                    break;

                case EnemyArchetype.Crawler:
                    switch (kind)
                    {
                        case ZombieVocalKind.Idle: return FirstNonEmpty(_crawlerIdleHiss, _walkerIdle);
                        case ZombieVocalKind.Investigate: return FirstNonEmpty(_walkerInvestigate, _crawlerIdleHiss, _walkerIdle);
                        case ZombieVocalKind.Aggro: return FirstNonEmpty(_crawlerAmbushAggro, _walkerAggro);
                        case ZombieVocalKind.Chase: return FirstNonEmpty(_crawlerIdleHiss, _crawlerAmbushAggro, _walkerChase);
                        case ZombieVocalKind.Attack: return FirstNonEmpty(_crawlerAttack, _walkerAttack);
                        case ZombieVocalKind.Pain: return FirstNonEmpty(_crawlerPain, _walkerPain);
                        case ZombieVocalKind.Death: return FirstNonEmpty(_crawlerDeath, _walkerDeath);
                    }
                    break;

                case EnemyArchetype.Bruiser:
                    switch (kind)
                    {
                        case ZombieVocalKind.Idle: return FirstNonEmpty(_bruiserIdle, _walkerIdle);
                        case ZombieVocalKind.Investigate: return FirstNonEmpty(_walkerInvestigate, _bruiserIdle, _walkerIdle);
                        case ZombieVocalKind.Aggro: return FirstNonEmpty(_bruiserAggro, _bruiserChargeRoar, _walkerAggro);
                        case ZombieVocalKind.Chase: return FirstNonEmpty(_bruiserAggro, _bruiserIdle, _walkerChase);
                        case ZombieVocalKind.Attack: return FirstNonEmpty(_bruiserAttack, _walkerAttack);
                        case ZombieVocalKind.Pain: return FirstNonEmpty(_bruiserPain, _walkerPain);
                        case ZombieVocalKind.Death: return FirstNonEmpty(_bruiserDeath, _walkerDeath);
                    }
                    break;
            }

            switch (kind)
            {
                case ZombieVocalKind.Idle: return FirstNonEmpty(_walkerIdle);
                case ZombieVocalKind.Investigate: return FirstNonEmpty(_walkerInvestigate, _walkerIdle);
                case ZombieVocalKind.Aggro: return FirstNonEmpty(_walkerAggro, _walkerIdle);
                case ZombieVocalKind.Chase: return FirstNonEmpty(_walkerChase, _walkerAggro, _walkerIdle);
                case ZombieVocalKind.Attack: return FirstNonEmpty(_walkerAttack, _walkerAggro);
                case ZombieVocalKind.Pain: return FirstNonEmpty(_walkerPain, _walkerAttack);
                case ZombieVocalKind.Death: return FirstNonEmpty(_walkerDeath, _walkerPain);
                default: return FirstNonEmpty(_walkerIdle);
            }
        }

        public AudioClip[] GetFootstepClips(CombatSurfaceType surface, FootstepGaitProfile profile)
        {
            EnsureLoaded();
            if (_footsteps == null)
            {
                return _emptyClips;
            }

            int surfaceIndex = MapSurfaceIndex(surface);
            int gaitIndex = MapGaitIndex(profile);
            AudioClip[] primary = _footsteps[(surfaceIndex * GaitBankCount) + gaitIndex];
            if (primary != null && primary.Length > 0)
            {
                return primary;
            }

            // Fallback to ConcreteAsphalt for the same gait profile if a surface bucket is missing.
            AudioClip[] fallbackSurface = _footsteps[gaitIndex];
            if (fallbackSurface != null && fallbackSurface.Length > 0)
            {
                return fallbackSurface;
            }

            // Last-resort fallback to ConcreteAsphalt boot_walk.
            AudioClip[] baseFallback = _footsteps[0];
            return baseFallback != null && baseFallback.Length > 0 ? baseFallback : _emptyClips;
        }

        private AudioClip[] GetArchetypeAggro(EnemyArchetype archetype)
        {
            switch (archetype)
            {
                case EnemyArchetype.Runner: return _runnerAggro;
                case EnemyArchetype.Howler: return _howlerWindup;
                case EnemyArchetype.Riot: return _riotAggro;
                case EnemyArchetype.Crawler: return _crawlerAmbushAggro;
                case EnemyArchetype.Bruiser: return _bruiserAggro;
                default: return _walkerAggro;
            }
        }

        private AudioClip[] LoadBank(string folderPath, string prefix, int count, ref int loadedCount)
        {
            var temp = new AudioClip[count];
            int valid = 0;
            for (int i = 0; i < count; i++)
            {
                string resourcePath = $"{folderPath}/{prefix}_{i + 1:00}";
                AudioClip clip = Resources.Load<AudioClip>(resourcePath);
                if (clip != null)
                {
                    temp[valid++] = clip;
                    loadedCount++;
                }
            }

            if (valid == 0)
            {
                return _emptyClips;
            }

            if (valid == count)
            {
                return temp;
            }

            var compacted = new AudioClip[valid];
            for (int i = 0; i < valid; i++)
            {
                compacted[i] = temp[i];
            }

            return compacted;
        }

        private AudioClip[] FirstNonEmpty(AudioClip[] first)
        {
            return first != null && first.Length > 0 ? first : _emptyClips;
        }

        private AudioClip[] FirstNonEmpty(AudioClip[] first, AudioClip[] second)
        {
            if (first != null && first.Length > 0) return first;
            return second != null && second.Length > 0 ? second : _emptyClips;
        }

        private AudioClip[] FirstNonEmpty(AudioClip[] first, AudioClip[] second, AudioClip[] third)
        {
            if (first != null && first.Length > 0) return first;
            if (second != null && second.Length > 0) return second;
            return third != null && third.Length > 0 ? third : _emptyClips;
        }

        private static int MapSurfaceIndex(CombatSurfaceType surface)
        {
            switch (surface)
            {
                case CombatSurfaceType.Wood: return 1;
                case CombatSurfaceType.DirtFoliage: return 2;
                case CombatSurfaceType.Metal: return 3;
                case CombatSurfaceType.ConcreteAsphalt:
                case CombatSurfaceType.None:
                case CombatSurfaceType.Flesh:
                default: return 0;
            }
        }

        private static int MapGaitIndex(FootstepGaitProfile profile)
        {
            switch (profile)
            {
                case FootstepGaitProfile.PlayerSprint:
                case FootstepGaitProfile.RunnerSprint:
                    return 1; // boot_run
                case FootstepGaitProfile.WalkerShuffle:
                    return 2; // shuffle
                case FootstepGaitProfile.RiotBoot:
                case FootstepGaitProfile.BruiserStomp:
                    return 3; // heavy_stomp
                case FootstepGaitProfile.CrawlerScrape:
                    return 4; // crawl_scrape
                case FootstepGaitProfile.PlayerWalk:
                case FootstepGaitProfile.RaiderBoot:
                case FootstepGaitProfile.PlayerCrouch:
                case FootstepGaitProfile.HowlerLight:
                default:
                    return 0; // boot_walk
            }
        }

        private static string GetSurfaceFolderName(int surfaceIndex)
        {
            switch (surfaceIndex)
            {
                case 1: return "Wood";
                case 2: return "DirtFoliage";
                case 3: return "Metal";
                default: return "ConcreteAsphalt";
            }
        }

        private static string GetGaitPrefixName(int gaitIndex)
        {
            switch (gaitIndex)
            {
                case 1: return "boot_run";
                case 2: return "shuffle";
                case 3: return "heavy_stomp";
                case 4: return "crawl_scrape";
                default: return "boot_walk";
            }
        }
    }
}
