#!/usr/bin/env python3
"""Unit tests for the ZSE CC0-1.0 audio bank (zombies, footsteps, ambience, foley, UI) and its auditor."""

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

import audit_audio_bank  # noqa: E402
import build_ambience_and_foley_audio_bank  # noqa: E402
import build_zombie_audio_bank  # noqa: E402


def _write_test_wav(path: Path, data: np.ndarray, sr: int = 44100, channels: int = 1) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.rint(np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


class TestAudioBank(unittest.TestCase):
    def test_real_bank_passes_full_audit_and_has_215_clips(self) -> None:
        report = audit_audio_bank.audit_bank(REPO_ROOT)
        self.assertTrue(report.ok, f"Audit failed with errors: {report.errors[:10]}")
        self.assertEqual(report.checked_clips, 215)
        self.assertEqual(report.passed_clips, 215)
        self.assertLess(report.estimated_vorbis_mb_96k, 6.0)

    def test_manifest_counts_and_canonical_paths_match_spec(self) -> None:
        manifest_path = REPO_ROOT / "Tools" / "Audio" / "audio_manifest.json"
        data = json.loads(manifest_path.read_text(encoding="utf-8"))
        entries = data["entries"]
        self.assertEqual(len(entries), 215)
        paths = {e["relativePath"] for e in entries}

        for surf in ("ConcreteAsphalt", "Wood", "DirtFoliage", "Metal"):
            for gait in ("boot_walk", "boot_run", "shuffle", "heavy_stomp", "crawl_scrape"):
                for i in range(1, 5):
                    self.assertIn(f"Assets/_Project/Resources/Audio/Footsteps/{surf}/{gait}_{i:02d}.wav", paths)

        for i in range(1, 4):
            self.assertIn(f"Assets/_Project/Resources/Audio/Footsteps/Foley/riot_gear_rattle_{i:02d}.wav", paths)
            self.assertIn(f"Assets/_Project/Resources/Audio/Footsteps/Foley/body_fall_{i:02d}.wav", paths)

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

        expected_ambience = (
            "amb_day_gust_foliage_01.wav",
            "amb_day_gust_foliage_02.wav",
            "amb_day_metal_rattle_01.wav",
            "amb_day_metal_rattle_02.wav",
            "amb_day_branch_creak_01.wav",
            "amb_day_branch_creak_02.wav",
            "amb_night_gate_creak_01.wav",
            "amb_night_gate_creak_02.wav",
            "amb_night_distant_thud_01.wav",
            "amb_night_distant_thud_02.wav",
            "amb_night_draft_hush_01.wav",
            "amb_night_draft_hush_02.wav",
        )
        for name in expected_ambience:
            self.assertIn(f"Assets/_Project/Resources/Audio/Ambience/{name}", paths)

        expected_foley = (
            "heartbeat_pulse_01.wav",
            "heartbeat_pulse_02.wav",
            "breath_heavy_01.wav",
            "breath_heavy_02.wav",
            "breath_hold_in.wav",
            "breath_hold_out.wav",
            "use_bandage_01.wav",
            "use_bandage_02.wav",
            "use_medkit_01.wav",
            "use_medkit_02.wav",
            "use_antidote.wav",
            "use_food_01.wav",
            "use_food_02.wav",
            "use_drink_01.wav",
            "use_drink_02.wav",
            "weapon_equip_light.wav",
            "weapon_equip_heavy.wav",
            "reload_mag_out.wav",
            "reload_mag_in.wav",
            "reload_bolt_rack.wav",
            "reload_shotgun_shell_01.wav",
            "reload_shotgun_shell_02.wav",
            "reload_shotgun_pump.wav",
        )
        for name in expected_foley:
            self.assertIn(f"Assets/_Project/Resources/Audio/Foley/{name}", paths)

        expected_ui = ("ui_click.wav", "ui_confirm.wav", "ui_error.wav")
        for name in expected_ui:
            self.assertIn(f"Assets/_Project/Resources/Audio/UI/{name}", paths)

        # Verify zero orphaned .meta files and 1:1 .wav.meta parity once Unity has imported each folder
        for sub in ("Zombies", "Footsteps", "Ambience", "Foley", "UI"):
            sub_dir = REPO_ROOT / "Assets/_Project/Resources/Audio" / sub
            metas = list(sub_dir.rglob("*.meta"))
            for meta in metas:
                target = meta.with_suffix("")
                self.assertTrue(target.exists(), f"Orphaned .meta file without matching asset/folder: {meta}")
            if metas:
                for wav in sub_dir.rglob("*.wav"):
                    wav_meta = wav.with_name(wav.name + ".meta")
                    self.assertTrue(wav_meta.exists(), f"Missing .meta for imported WAV: {wav}")

    def test_archetype_acoustic_signatures_differ_meaningfully(self) -> None:
        """Smoke-test distinct spectral traits: Bruiser bass, Riot mask band, Howler highs, Crawler shuffle/scrape."""
        def load_mono(rel: str) -> np.ndarray:
            with wave.open(str(REPO_ROOT / rel), "rb") as wf:
                return np.frombuffer(wf.readframes(wf.getnframes()), dtype="<i2").astype(np.float64) / 32768.0

        def band_energy_ratio(x: np.ndarray, lo: float, hi: float) -> float:
            spec = np.abs(np.fft.rfft(x * np.hanning(len(x)))) ** 2
            freqs = np.fft.rfftfreq(len(x), d=1.0 / 44100.0)
            return float(np.sum(spec[(freqs >= lo) & (freqs <= hi)]) / (np.sum(spec) + 1e-24))

        bruiser_roar = load_mono("Assets/_Project/Resources/Audio/Zombies/Bruiser/charge_roar_01.wav")
        howler_scream = load_mono("Assets/_Project/Resources/Audio/Zombies/Howler/scream_01.wav")
        riot_aggro = load_mono("Assets/_Project/Resources/Audio/Zombies/Riot/aggro_01.wav")

        # Bruiser roar carries strong 50-120 Hz sub-bass chest energy vs Howler scream
        self.assertGreater(band_energy_ratio(bruiser_roar, 50, 125), 0.12)
        self.assertGreater(band_energy_ratio(bruiser_roar, 50, 125), band_energy_ratio(howler_scream, 50, 125) * 4.0)

        # Howler scream puts major energy above 1 kHz vs Bruiser
        self.assertGreater(band_energy_ratio(howler_scream, 1000, 4500), 0.25)

        # Riot vocal energy is strongly concentrated inside the gas-mask band (280-1650 Hz)
        self.assertGreater(band_energy_ratio(riot_aggro, 260, 1700), 0.78)
        self.assertLess(band_energy_ratio(riot_aggro, 2200, 12000), 0.05)

    def test_ambience_foley_ui_acoustic_signatures_differ_meaningfully(self) -> None:
        """Smoke-test distinct spectral traits and non-identical siblings across Ambience, Foley & UI."""
        def load_mono(rel: str) -> np.ndarray:
            with wave.open(str(REPO_ROOT / rel), "rb") as wf:
                return np.frombuffer(wf.readframes(wf.getnframes()), dtype="<i2").astype(np.float64) / 32768.0

        def band_energy_ratio(x: np.ndarray, lo: float, hi: float) -> float:
            spec = np.abs(np.fft.rfft(x * np.hanning(len(x)))) ** 2
            freqs = np.fft.rfftfreq(len(x), d=1.0 / 44100.0)
            return float(np.sum(spec[(freqs >= lo) & (freqs <= hi)]) / (np.sum(spec) + 1e-24))

        def spectral_centroid_hz(x: np.ndarray) -> float:
            spec = np.abs(np.fft.rfft(x * np.hanning(len(x)))) ** 2
            freqs = np.fft.rfftfreq(len(x), d=1.0 / 44100.0)
            return float(np.sum(freqs * spec) / (np.sum(spec) + 1e-24))

        thud = load_mono("Assets/_Project/Resources/Audio/Ambience/amb_night_distant_thud_01.wav")
        draft = load_mono("Assets/_Project/Resources/Audio/Ambience/amb_night_draft_hush_01.wav")
        gust = load_mono("Assets/_Project/Resources/Audio/Ambience/amb_day_gust_foliage_01.wav")
        heart = load_mono("Assets/_Project/Resources/Audio/Foley/heartbeat_pulse_01.wav")
        ui_click = load_mono("Assets/_Project/Resources/Audio/UI/ui_click.wav")
        ui_confirm = load_mono("Assets/_Project/Resources/Audio/UI/ui_confirm.wav")
        ui_error = load_mono("Assets/_Project/Resources/Audio/UI/ui_error.wav")

        # Distant night thud lives strongly in 40-260 Hz vs daytime foliage gust
        self.assertGreater(band_energy_ratio(thud, 40, 260), 0.80)
        self.assertGreater(band_energy_ratio(gust, 800, 4000), band_energy_ratio(draft, 800, 4000) * 3.0)

        # Night draft hush stays softly low-passed (minimal harsh energy > 1.2 kHz)
        self.assertLess(band_energy_ratio(draft, 1200, 12000), 0.03)

        # Heartbeat is deep chest-thump energy, while UI click is much crisper & shorter
        self.assertGreater(band_energy_ratio(heart, 40, 160), 0.70)
        self.assertGreater(spectral_centroid_hz(ui_click), spectral_centroid_hz(heart) * 5.0)
        self.assertLess(spectral_centroid_hz(ui_error), spectral_centroid_hz(ui_confirm) * 0.65)

        # Sibling _01 vs _02 files must not be bit-identical
        sibling_pairs = (
            ("Ambience/amb_day_gust_foliage_01.wav", "Ambience/amb_day_gust_foliage_02.wav"),
            ("Ambience/amb_day_metal_rattle_01.wav", "Ambience/amb_day_metal_rattle_02.wav"),
            ("Ambience/amb_day_branch_creak_01.wav", "Ambience/amb_day_branch_creak_02.wav"),
            ("Ambience/amb_night_gate_creak_01.wav", "Ambience/amb_night_gate_creak_02.wav"),
            ("Ambience/amb_night_distant_thud_01.wav", "Ambience/amb_night_distant_thud_02.wav"),
            ("Ambience/amb_night_draft_hush_01.wav", "Ambience/amb_night_draft_hush_02.wav"),
            ("Foley/heartbeat_pulse_01.wav", "Foley/heartbeat_pulse_02.wav"),
            ("Foley/breath_heavy_01.wav", "Foley/breath_heavy_02.wav"),
            ("Foley/use_bandage_01.wav", "Foley/use_bandage_02.wav"),
            ("Foley/use_medkit_01.wav", "Foley/use_medkit_02.wav"),
            ("Foley/use_food_01.wav", "Foley/use_food_02.wav"),
            ("Foley/use_drink_01.wav", "Foley/use_drink_02.wav"),
            ("Foley/reload_shotgun_shell_01.wav", "Foley/reload_shotgun_shell_02.wav"),
        )
        base = REPO_ROOT / "Assets/_Project/Resources/Audio"
        for a, b in sibling_pairs:
            ha = hashlib.sha256((base / a).read_bytes()).hexdigest()
            hb = hashlib.sha256((base / b).read_bytes()).hexdigest()
            self.assertNotEqual(ha, hb, f"Bit-identical siblings: {a} and {b}")

    def test_ambience_and_foley_deterministic_seed_and_rebuild_hash(self) -> None:
        specs = {s.clip_id: s for s in build_ambience_and_foley_audio_bank.build_catalog()}
        self.assertEqual(len(specs), 38)
        for cid in ("Night.amb_night_gate_creak_01", "Weapon.reload_shotgun_pump", "UI.ui_confirm"):
            spec = specs[cid]
            rng_a = np.random.default_rng(build_ambience_and_foley_audio_bank.stable_seed(spec.clip_id))
            rng_b = np.random.default_rng(build_ambience_and_foley_audio_bank.stable_seed(spec.clip_id))
            wav_a = build_ambience_and_foley_audio_bank.finalize_clip(
                spec.generator(rng_a, spec.variant),
                spec.target_rms,
                hp_cutoff_hz=spec.hp_cutoff_hz,
                fade_in_sec=spec.fade_in_sec,
                fade_out_sec=spec.fade_out_sec,
            )
            wav_b = build_ambience_and_foley_audio_bank.finalize_clip(
                spec.generator(rng_b, spec.variant),
                spec.target_rms,
                hp_cutoff_hz=spec.hp_cutoff_hz,
                fade_in_sec=spec.fade_in_sec,
                fade_out_sec=spec.fade_out_sec,
            )
            self.assertEqual(
                hashlib.sha256(wav_a.tobytes()).hexdigest(),
                hashlib.sha256(wav_b.tobytes()).hexdigest(),
                f"Non-deterministic output for {cid}",
            )

    def _make_single_entry_temp_bank(self, tmpdir: Path, rel: str, **overrides: object) -> Path:
        entry = {
            "relativePath": rel,
            "category": "vocal",
            "archetypeOrSurface": "Walker",
            "sourceType": "cc0_procedural_dsp_recipe",
            "license": "CC0-1.0",
            "sourceRef": "recipe:test.v1|id:test.01|seed:12345",
            "targetRms": 0.14,
            "maxPeakLinear": 0.835,
            "minDurationSec": 0.4,
            "maxDurationSec": 1.2,
            "recommendedLoadType": "CompressedInMemory",
        }
        entry.update(overrides)
        manifest = {"schemaVersion": 1, "entries": [entry]}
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
            sig[len(sig) // 2] = 0.99  # exceeds 0.92 hard limit
            sig[0] = 0.0
            sig[-1] = 0.0
            _write_test_wav(root / rel, sig)
            mpath = self._make_single_entry_temp_bank(root, rel)
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("peak" in e for e in rep.errors), rep.errors)

    def test_audit_rejects_stereo_wav(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            n = int(0.7 * 44100)
            mono = np.zeros(n, dtype=np.float64)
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

    def test_audit_rejects_non_cc0_license_and_unlisted_file(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rel = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_01.wav"
            extra = "Assets/_Project/Resources/Audio/Zombies/Walker/idle_02.wav"
            src = REPO_ROOT / rel
            (root / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, root / rel)
            shutil.copyfile(src, root / extra)
            mpath = self._make_single_entry_temp_bank(
                root, rel, license="CC-BY-NC-4.0", minDurationSec=0.6, maxDurationSec=1.5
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
                "sourceType": "cc0_procedural_dsp_recipe",
                "license": "CC0-1.0",
                "sourceRef": "recipe:test|seed:1",
                "targetRms": 0.135,
                "maxPeakLinear": 0.835,
                "minDurationSec": 0.72,
                "maxDurationSec": 1.40,
                "recommendedLoadType": "CompressedInMemory",
            }
            manifest = {
                "schemaVersion": 1,
                "entries": [dict(base_entry, relativePath=rel1), dict(base_entry, relativePath=rel2)],
            }
            mpath = root / "Tools/Audio/audio_manifest.json"
            mpath.parent.mkdir(parents=True, exist_ok=True)
            mpath.write_text(json.dumps(manifest), encoding="utf-8")
            rep = audit_audio_bank.audit_bank(root, mpath)
            self.assertFalse(rep.ok)
            self.assertTrue(any("bit-identical duplicate" in e for e in rep.errors), rep.errors)

    def test_deterministic_seed_and_rebuild_hash(self) -> None:
        specs = {s.clip_id: s for s in build_zombie_audio_bank.build_catalog()}
        spec = specs["Howler.scream.01"]
        rng_a = np.random.default_rng(build_zombie_audio_bank.stable_seed(spec.clip_id))
        rng_b = np.random.default_rng(build_zombie_audio_bank.stable_seed(spec.clip_id))
        wav_a = build_zombie_audio_bank.finalize_clip(spec.generator(rng_a, spec.variant), spec.target_rms)
        wav_b = build_zombie_audio_bank.finalize_clip(spec.generator(rng_b, spec.variant), spec.target_rms)
        ha = hashlib.sha256(wav_a.tobytes()).hexdigest()
        hb = hashlib.sha256(wav_b.tobytes()).hexdigest()
        self.assertEqual(ha, hb)


if __name__ == "__main__":
    unittest.main()
