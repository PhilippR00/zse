#!/usr/bin/env python3
"""Unit tests for ZSE Audio-Pipeline v2 (284 WAVs, catalog, Soft-Warm mastering & auditor)."""

from __future__ import annotations

import hashlib
import json
import math
import shutil
import sys
import tempfile
import unittest
import wave
from pathlib import Path

import numpy as np

TOOLS_AUDIO_DIR = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS_AUDIO_DIR.parents[1]
if str(TOOLS_AUDIO_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_AUDIO_DIR))

import audio_mastering  # noqa: E402
import audit_audio_bank  # noqa: E402
import build_audio_v2  # noqa: E402


def _write_test_wav(path: Path, data: np.ndarray, sr: int = 44100, channels: int = 1) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.rint(np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


class TestAudioBankV2(unittest.TestCase):
    def test_legacy_dsp_builders_removed_single_owner_rule(self) -> None:
        self.assertFalse((TOOLS_AUDIO_DIR / "build_zombie_audio_bank.py").exists())
        self.assertFalse((TOOLS_AUDIO_DIR / "build_ambience_and_foley_audio_bank.py").exists())
        self.assertTrue((TOOLS_AUDIO_DIR / "build_audio_v2.py").exists())
        self.assertTrue((TOOLS_AUDIO_DIR / "audio_catalog.json").exists())

    def test_catalog_validates_cleanly_and_has_284_entries(self) -> None:
        catalog = json.loads((TOOLS_AUDIO_DIR / "audio_catalog.json").read_text(encoding="utf-8"))
        self.assertEqual(catalog["schemaVersion"], 2)
        self.assertEqual(len(catalog["entries"]), 284)
        self.assertEqual(build_audio_v2.validate_catalog(catalog), [])

    def test_real_bank_passes_full_audit_and_has_284_clips(self) -> None:
        report = audit_audio_bank.audit_bank(REPO_ROOT)
        self.assertTrue(report.ok, f"Audit failed with errors: {report.errors[:10]}")
        self.assertEqual(report.checked_clips, 284)
        self.assertEqual(report.passed_clips, 284)
        self.assertLess(report.estimated_vorbis_mb_96k, 10.0)

    def test_manifest_counts_and_canonical_paths_match_v2_spec(self) -> None:
        manifest_path = REPO_ROOT / "Tools" / "Audio" / "audio_manifest.json"
        data = json.loads(manifest_path.read_text(encoding="utf-8"))
        self.assertEqual(data["schemaVersion"], 2)
        entries = data["entries"]
        self.assertEqual(len(entries), 284)
        paths = {e["relativePath"] for e in entries}

        # Zero procedural DSP legacy sourceType remaining
        for e in entries:
            self.assertNotEqual(e["sourceType"], "cc0_procedural_dsp_recipe")
            self.assertIn(e["license"], audit_audio_bank.ALLOWED_LICENSES)

        # 4 surfaces x 5 gaits x 4 variants = 80
        for surf in ("ConcreteAsphalt", "Wood", "DirtFoliage", "Metal"):
            for gait in ("boot_walk", "boot_run", "shuffle", "heavy_stomp", "crawl_scrape"):
                for i in range(1, 5):
                    self.assertIn(f"Assets/_Project/Resources/Audio/Footsteps/{surf}/{gait}_{i:02d}.wav", paths)

        # Footsteps/Foley = 6
        for i in range(1, 4):
            self.assertIn(f"Assets/_Project/Resources/Audio/Footsteps/Foley/riot_gear_rattle_{i:02d}.wav", paths)
            self.assertIn(f"Assets/_Project/Resources/Audio/Footsteps/Foley/body_fall_{i:02d}.wav", paths)

        # Zombies + Zombies/Ambient = 91
        expected_vocals = {
            "Walker": {"idle": 4, "investigate": 2, "aggro": 3, "chase": 3, "attack": 3, "pain": 3, "death": 3},
            "Runner": {"idle": 2, "aggro": 3, "chase_pant": 3, "attack": 3, "pain": 2, "death": 2},
            "Howler": {"idle_whimper": 2, "windup": 2, "scream": 2, "pain": 2, "death": 2},
            "Riot": {"idle": 3, "aggro": 2, "chase": 2, "attack": 2, "pain": 2, "death": 2},
            "Crawler": {"idle_hiss": 3, "ambush_aggro": 2, "attack": 2, "pain": 2, "death": 2},
            "Bruiser": {"idle": 3, "aggro": 2, "charge_roar": 2, "attack": 2, "pain": 2, "death": 2},
            "Ambient": {"feeder": 3, "sleeper_wake": 2, "door_knock": 3},
        }
        for arch, kinds in expected_vocals.items():
            for kind, cnt in kinds.items():
                for i in range(1, cnt + 1):
                    self.assertIn(f"Assets/_Project/Resources/Audio/Zombies/{arch}/{kind}_{i:02d}.wav", paths)

        # 6 Sector Beds + 18 Sector Stingers = 24
        for sec in range(1, 7):
            self.assertIn(f"Assets/_Project/Resources/Audio/Ambience/Sectors/bed_sector_{sec:02d}.wav", paths)
            for s in range(1, 4):
                self.assertIn(f"Assets/_Project/Resources/Audio/Ambience/Sectors/stinger_sector_{sec:02d}_{s:02d}.wav", paths)

        # 45 Combat clips (full ZseProceduralAudio.cs replacement)
        combat_names = (
            "ZSE_Gunshot9mm", "ZSE_GunshotSuppressed", "ZSE_GunshotSmg9mm", "ZSE_GunshotShotgun12g",
            "ZSE_GunshotCarbine556", "ZSE_GunshotDmrSks", "ZSE_GunshotSniper308", "ZSE_RaiderGunshot",
            "ZSE_CrowbarSwing", "ZSE_CrowbarHit", "ZSE_KnifeSwing", "ZSE_KnifeHit",
            "ZSE_FireAxeSwing", "ZSE_FireAxeHit", "ZSE_WoodBatSwing", "ZSE_WoodBatHit",
            "ZSE_SledgeSwing", "ZSE_SledgeHit", "ZSE_KillThud",
            "ZSE_JumpTakeoff", "ZSE_Land_01", "ZSE_Land_02", "ZSE_Land_03",
            "ZSE_FlashlightClick", "ZSE_FireModeClick", "ZSE_LootLatch", "ZSE_ZombieBite",
            "ZSE_ExfilSiren", "ZSE_ReloadSlide", "ZSE_DryFireClick",
            "ZSE_ImpactFlesh", "ZSE_ImpactHeadshotCrunch", "ZSE_ImpactConcrete", "ZSE_ImpactMetal",
            "ZSE_ImpactWood", "ZSE_ImpactDirt", "ZSE_MeleeImpactHard", "ZSE_MeleeImpactMetal",
            "ZSE_HowlerScream", "ZSE_BruiserRoar", "ZSE_DoorKnock",
            "ZSE_RaiderReload", "ZSE_RaiderCallout", "ZSE_TripwireRattle", "ZSE_ChestUnlock",
        )
        for cname in combat_names:
            self.assertIn(f"Assets/_Project/Resources/Audio/Combat/{cname}.wav", paths)

        # Verify zero orphaned .meta files across all 6 audio subfolders
        for sub in ("Zombies", "Footsteps", "Ambience", "Foley", "UI", "Combat"):
            sub_dir = REPO_ROOT / "Assets/_Project/Resources/Audio" / sub
            if not sub_dir.exists():
                continue
            metas = list(sub_dir.rglob("*.meta"))
            for meta in metas:
                target = meta.with_suffix("")
                self.assertTrue(target.exists(), f"Orphaned .meta without asset/folder: {meta}")

    def test_soft_warm_mastering_is_deterministic_and_bounded(self) -> None:
        rng = np.random.default_rng(1234)
        t = np.linspace(0.0, 0.9, int(0.9 * 44100), endpoint=False)
        raw = 0.4 * np.sin(2 * math.pi * 160 * t) + 0.25 * rng.standard_normal(len(t))
        a = audio_mastering.master_clip(raw, "weapon", max_duration_sec=0.8, min_duration_sec=0.2)
        b = audio_mastering.master_clip(raw, "weapon", max_duration_sec=0.8, min_duration_sec=0.2)
        self.assertEqual(hashlib.sha256(a.tobytes()).hexdigest(), hashlib.sha256(b.tobytes()).hexdigest())
        self.assertLessEqual(float(np.max(np.abs(a))), 0.725)
        self.assertEqual(float(a[0]), 0.0)
        self.assertEqual(float(a[-1]), 0.0)

    def test_riot_helmet_filter_concentrates_energy_in_mask_band(self) -> None:
        with wave.open(str(REPO_ROOT / "Assets/_Project/Resources/Audio/Zombies/Riot/aggro_01.wav"), "rb") as wf:
            x = np.frombuffer(wf.readframes(wf.getnframes()), dtype="<i2").astype(np.float64) / 32768.0
        spec = np.abs(np.fft.rfft(x * np.hanning(len(x)))) ** 2
        freqs = np.fft.rfftfreq(len(x), d=1.0 / 44100.0)
        mask_band = float(np.sum(spec[(freqs >= 200) & (freqs <= 1900)]) / (np.sum(spec) + 1e-24))
        high_band = float(np.sum(spec[(freqs >= 3000) & (freqs <= 12000)]) / (np.sum(spec) + 1e-24))
        self.assertGreater(mask_band, 0.70)
        self.assertLess(high_band, 0.08)

    def _make_single_entry_temp_bank(self, tmpdir: Path, rel: str, **overrides: object) -> Path:
        entry = {
            "relativePath": rel,
            "category": "vocal",
            "archetypeOrSurface": "Walker",
            "sourceType": "local_ai_ezaudio_mit",
            "license": "MIT",
            "sourceRef": "ezaudio:s3_l|family:test|seed:101",
            "channels": 1,
            "targetRms": 0.105,
            "maxPeakLinear": 0.66,
            "minDurationSec": 0.4,
            "maxDurationSec": 1.2,
            "recommendedLoadType": "CompressedInMemory",
        }
        entry.update(overrides)
        manifest = {"schemaVersion": 2, "entries": [entry]}
        manifest_path = tmpdir / "Tools/Audio/audio_manifest.json"
        manifest_path.parent.mkdir(parents=True, exist_ok=True)
        manifest_path.write_text(json.dumps(manifest), encoding="utf-8")
        return manifest_path

    def test_audit_rejects_clipping_peak(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            rng = np.random.default_rng(7)
            t = np.linspace(0.0, 0.8, int(0.8 * 44100), endpoint=False)
            sig = 0.20 * (np.sin(2 * math.pi * 120 * t) + 0.6 * np.sin(2 * math.pi * 240 * t) + 0.3 * np.sin(2 * math.pi * 510 * t))
            sig += 0.05 * rng.standard_normal(len(t))
            sig[len(sig) // 2] = 0.99
            sig[0] = 0.0
            sig[-1] = 0.0
            _write_test_wav(root / rel, sig)
            mpath = self._make_single_entry_temp_bank(root, rel)
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("peak" in e for e in rep.errors), rep.errors)

    def test_audit_rejects_stereo_on_mono_sfx(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            n = int(0.7 * 44100)
            t = np.arange(n) / 44100.0
            mono = 0.15 * np.sin(2 * math.pi * 140 * t) + 0.10 * np.sin(2 * math.pi * 310 * t)
            mono[0] = 0.0
            mono[-1] = 0.0
            stereo = np.column_stack([mono, mono]).reshape(-1)
            _write_test_wav(root / rel, stereo, channels=2)
            mpath = self._make_single_entry_temp_bank(root, rel)
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("channels=2" in e for e in rep.errors), rep.errors)

    def test_audit_rejects_unfiltered_white_noise(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            rng = np.random.default_rng(99)
            n = int(0.8 * 44100)
            noise = rng.uniform(-0.25, 0.25, size=n)
            noise[:500] *= np.linspace(0.0, 1.0, 500)
            noise[-500:] *= np.linspace(1.0, 0.0, 500)
            _write_test_wav(root / rel, noise)
            mpath = self._make_single_entry_temp_bank(root, rel)
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("unfiltered_white_noise" in e for e in rep.errors), rep.errors)

    def test_audit_rejects_pure_sine_beep(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            n = int(0.8 * 44100)
            t = np.arange(n) / 44100.0
            sine = 0.22 * np.sin(2 * math.pi * 440.0 * t)
            sine[:500] *= np.linspace(0.0, 1.0, 500)
            sine[-500:] *= np.linspace(1.0, 0.0, 500)
            _write_test_wav(root / rel, sine)
            mpath = self._make_single_entry_temp_bank(root, rel)
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("pure_tone_beep" in e for e in rep.errors), rep.errors)

    def test_audit_rejects_non_commercial_license_and_unlisted_file(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            extra = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_02.wav"
            src = REPO_ROOT / rel
            (root / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, root / rel)
            shutil.copyfile(src, root / extra)
            mpath = self._make_single_entry_temp_bank(
                root, rel, license="CC-BY-NC-4.0", minDurationSec=0.4, maxDurationSec=2.0
            )
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("invalid license" in e for e in rep.errors), rep.errors)
            self.assertTrue(any("missing from manifest" in e for e in rep.errors), rep.errors)

    def test_audit_rejects_bit_identical_siblings(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel1 = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            rel2 = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_02.wav"
            src = REPO_ROOT / rel1
            (root / rel1).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, root / rel1)
            shutil.copyfile(src, root / rel2)
            base_entry = {
                "category": "vocal",
                "archetypeOrSurface": "Walker",
                "sourceType": "local_ai_ezaudio_mit",
                "license": "MIT",
                "sourceRef": "ezaudio:s3_l|family:test|seed:101",
                "channels": 1,
                "targetRms": 0.105,
                "maxPeakLinear": 0.66,
                "minDurationSec": 0.4,
                "maxDurationSec": 2.0,
                "recommendedLoadType": "CompressedInMemory",
            }
            manifest = {
                "schemaVersion": 2,
                "entries": [dict(base_entry, relativePath=rel1), dict(base_entry, relativePath=rel2)],
            }
            mpath = root / "Tools/Audio/audio_manifest.json"
            mpath.parent.mkdir(parents=True, exist_ok=True)
            mpath.write_text(json.dumps(manifest), encoding="utf-8")
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("bit-identical duplicate" in e for e in rep.errors), rep.errors)


if __name__ == "__main__":
    unittest.main()
