"""Integer-only synthesis for the UI sound examples."""

from dataclasses import dataclass
from hashlib import sha256
from io import BytesIO
import struct
import wave


RATE = 48_000
FULL_SCALE = 32_767
MAX_CLIP_BYTES = 1_572_864
MAX_PACKAGE_BYTES = 12 * 1_024 * 1_024
MAX_PACK_SOUNDS = 32


@dataclass(frozen=True)
class Note:
    frequency: int
    duration_ms: int
    attack_ms: int
    release_ms: int
    gain: int
    gap_ms: int = 0


@dataclass(frozen=True)
class Cue:
    name: str
    harmonics: tuple[int, ...]
    notes: tuple[Note, ...]


HORN = Cue("horn", (16, 5, 2), (
    Note(294, 240, 18, 76, 14_400, 35),
    Note(440, 300, 23, 94, 13_700),
))
SWITCH_CLICK = Cue("switch-click", (8, 3, 2), (
    Note(1050, 38, 3, 31, 7_900, 9),
    Note(1360, 38, 4, 29, 5_300),
))
ALERT_CHIME = Cue("alert-chime", (16, 4, 1), (
    Note(620, 145, 8, 56, 13_800, 45),
    Note(523, 155, 8, 59, 12_100, 55),
    Note(620, 160, 8, 78, 13_200),
))
CUES = (HORN, SWITCH_CLICK, ALERT_CHIME)


def digest(data: bytes) -> str:
    return sha256(data).hexdigest()


def frames(milliseconds: int) -> int:
    return milliseconds * RATE // 1000


def oscillator(frame: int, frequency: int) -> int:
    # Bhaskara's sine approximation on a half-cycle, evaluated as a rational.
    phase = 2 * ((frame * frequency) % RATE)
    half = phase % RATE
    product = half * (RATE - half)
    magnitude = FULL_SCALE * 16 * product // (5 * RATE * RATE - 4 * product)
    return -magnitude if phase >= RATE else magnitude


def envelope(frame: int, length: int) -> int:
    # Smoothstep gives each attack and release zero slope at both ends.
    if frame >= length:
        return FULL_SCALE
    return FULL_SCALE * frame * frame * (3 * length - 2 * frame) // length**3


def synthesize(cue: Cue) -> bytes:
    samples = bytearray()
    total_weight = sum(cue.harmonics)
    for note in cue.notes:
        count = frames(note.duration_ms)
        attack = frames(note.attack_ms)
        release = frames(note.release_ms)
        for frame in range(count):
            tone = sum(weight * oscillator(frame, number * note.frequency)
                       for number, weight in enumerate(cue.harmonics, start=1))
            gain = min(envelope(frame, attack), envelope(count - 1 - frame, release))
            sample = tone * gain * note.gain // (total_weight * FULL_SCALE * FULL_SCALE)
            samples.extend(struct.pack("<h", sample))
        samples.extend(bytes(2 * frames(note.gap_ms)))

    destination = BytesIO()
    with wave.open(destination, "wb") as writer:
        writer.setnchannels(1)
        writer.setsampwidth(2)
        writer.setframerate(RATE)
        writer.writeframes(samples)
    return destination.getvalue()


def decoded_clip_bytes(sample_count: int, channels: int, sample_rate: int) -> int:
    if channels not in (1, 2) or not 22_050 <= sample_rate <= 48_000:
        raise ValueError("Expected mono or stereo audio at 22,050 to 48,000 Hz.")
    if not 0 < sample_count <= 8 * sample_rate:
        raise ValueError("An audio clip must last more than zero and at most eight seconds.")
    size = sample_count * channels * 4
    if size > MAX_CLIP_BYTES:
        raise ValueError("An audio clip may decode to at most 1.5 MiB.")
    return size


def sample_count(cue: Cue) -> int:
    return sum(frames(note.duration_ms + note.gap_ms) for note in cue.notes)


def verify_wave(cue: Cue, data: bytes) -> dict[str, int]:
    with wave.open(BytesIO(data), "rb") as reader:
        channels = reader.getnchannels()
        frequency = reader.getframerate()
        count = reader.getnframes()
        if (channels, frequency, count, reader.getsampwidth(), reader.getcomptype()) != (
                1, RATE, sample_count(cue), 2, "NONE"):
            raise ValueError(f"Unexpected PCM format or duration for {cue.name}.")
        frame_bytes = reader.readframes(count)
        if len(frame_bytes) != 2 * count or len(data) != 44 + len(frame_bytes):
            raise ValueError(f"Unexpected RIFF size for {cue.name}.")
    pcm = [frame[0] for frame in struct.iter_unpack("<h", frame_bytes)]
    peak = max(abs(value) for value in pcm)
    if pcm[0] or pcm[-1] or not 1_000 <= peak <= 16_000:
        raise ValueError(f"Invalid headroom or abrupt endpoint for {cue.name}.")
    return {"sampleCount": count, "channels": channels, "sampleRate": frequency,
            "decodedBytes": decoded_clip_bytes(count, channels, frequency)}
