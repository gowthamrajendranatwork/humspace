/**
 * Every sound is made here from tones and noise. There are no files to load or license, and the party's Wi-Fi does not
 * matter. Each function writes into any audio context, so a test can also record the result.
 */
type Place = { ctx: BaseAudioContext; out: AudioNode; at: number }
type Tone = { hz: number; to?: number; after?: number; seconds: number; volume: number; shape?: OscillatorType }

function tone({ ctx, out, at }: Place, { hz, to = hz, after = 0, seconds, volume, shape = "triangle" }: Tone) {
  const start = at + after
  const source = ctx.createOscillator()
  source.type = shape
  source.frequency.setValueAtTime(hz, start)
  source.frequency.exponentialRampToValueAtTime(to, start + seconds)
  source.connect(fade(ctx, out, start, seconds, volume))
  source.start(start)
  source.stop(start + seconds)
}

/** Noise through a filter: high for a clap, low for the skin of a drum. */
function noise({ ctx, out, at }: Place, { hz, after = 0, seconds, volume }: { hz: number; after?: number; seconds: number; volume: number }) {
  const start = at + after
  const samples = ctx.createBuffer(1, Math.ceil(ctx.sampleRate * seconds), ctx.sampleRate)
  samples.getChannelData(0).forEach((_, i, data) => (data[i] = Math.random() * 2 - 1))
  const source = ctx.createBufferSource()
  source.buffer = samples
  const filter = ctx.createBiquadFilter()
  filter.type = "bandpass"
  filter.frequency.value = hz
  source.connect(filter).connect(fade(ctx, out, start, seconds, volume))
  source.start(start)
}

/** Every sound starts at once and dies away, so none ends with a click. */
function fade(ctx: BaseAudioContext, out: AudioNode, start: number, seconds: number, volume: number) {
  const gain = ctx.createGain()
  gain.gain.setValueAtTime(0.0001, start)
  gain.gain.exponentialRampToValueAtTime(volume, start + 0.008)
  gain.gain.exponentialRampToValueAtTime(0.0001, start + seconds)
  gain.connect(out)
  return gain
}

const melody = (place: Place, notes: [hz: number, after: number, seconds: number][], volume: number) => {
  for (const [hz, after, seconds] of notes) {
    tone(place, { hz, after, seconds, volume })
    tone(place, { hz: hz * 2, after, seconds: seconds * 0.6, volume: volume * 0.3, shape: "sine" })
  }
}

const applause = (place: Place, after: number, seconds: number) => {
  for (let i = 0; i < seconds * 45; i++) {
    noise(place, { hz: 900 + Math.random() * 1600, after: after + Math.random() * seconds, seconds: 0.05, volume: 0.25 * Math.random() + 0.05 })
  }
}

const drum = (place: Place, after: number, volume: number) => {
  tone(place, { hz: 170, to: 62, after, seconds: 0.24, volume, shape: "sine" })
  noise(place, { hz: 300, after, seconds: 0.04, volume: volume * 0.5 })
}

const stick = (place: Place, after: number, volume: number) => {
  tone(place, { hz: 420, to: 330, after, seconds: 0.07, volume })
  noise(place, { hz: 2400, after, seconds: 0.03, volume })
}

export const sounds = {
  join: (p: Place) =>
    melody(
      p,
      [
        [523, 0, 0.15],
        [784, 0.09, 0.3],
      ],
      0.3,
    ),
  start: (p: Place) => {
    drum(p, 0, 0.8)
    drum(p, 0.16, 0.8)
    drum(p, 0.32, 1)
    tone(p, { hz: 660, to: 1320, after: 0.32, seconds: 0.4, volume: 0.25 })
  },
  tick: (p: Place) => stick(p, 0, 0.5),
  /** One of many in rapid fire, so it is short. */
  point: (p: Place) =>
    melody(
      p,
      [
        [784, 0, 0.12],
        [1175, 0.08, 0.35],
      ],
      0.4,
    ),
  correct: (p: Place) => {
    melody(
      p,
      [
        [523, 0, 0.2],
        [659, 0.11, 0.2],
        [784, 0.22, 0.2],
        [1047, 0.33, 0.7],
      ],
      0.4,
    )
    applause(p, 0.3, 1.4)
  },
  bonus: (p: Place) => {
    melody(
      p,
      [
        [523, 0, 0.16],
        [659, 0.09, 0.16],
        [784, 0.18, 0.16],
        [1047, 0.27, 0.16],
        [1319, 0.36, 0.16],
        [1568, 0.45, 0.9],
      ],
      0.4,
    )
    drum(p, 0.45, 0.8)
    applause(p, 0.4, 2.2)
  },
  /** A drum roll, while the other team can still object. */
  claimed: (p: Place) => {
    for (let i = 0; i < 22; i++) {
      noise(p, { hz: 500, after: i * 0.055, seconds: 0.07, volume: 0.4 + i * 0.05 })
    }
  },
  missed: (p: Place) => {
    tone(p, { hz: 392, to: 370, seconds: 0.22, volume: 0.35 })
    tone(p, { hz: 294, to: 262, after: 0.2, seconds: 0.45, volume: 0.35 })
  },
  timeUp: (p: Place) => {
    for (const after of [0, 0.28]) {
      tone(p, { hz: 156, after, seconds: after ? 0.8 : 0.22, volume: 0.3, shape: "sawtooth" })
      tone(p, { hz: 148, after, seconds: after ? 0.8 : 0.22, volume: 0.3, shape: "square" })
    }
  },
  winner: (p: Place) => {
    melody(
      p,
      [
        [523, 0, 0.18],
        [523, 0.18, 0.18],
        [523, 0.36, 0.18],
        [698, 0.54, 0.5],
        [880, 0.9, 0.3],
        [784, 1.15, 0.2],
        [880, 1.35, 0.2],
        [1047, 1.55, 1.3],
      ],
      0.4,
    )
    for (const after of [0, 0.36, 0.54, 0.9, 1.15, 1.35, 1.55, 1.67, 1.79]) {
      drum(p, after, 0.7)
    }
    applause(p, 1.5, 3.5)
  },
}

export type Sound = keyof typeof sounds

/** One bar of a street drum rhythm. It stays under the voices, because the team is guessing out loud. */
export function beat(place: Place, step: number) {
  for (const [at, volume] of [
    [0, 0.5],
    [3, 0.35],
    [6, 0.45],
    [8, 0.5],
    [11, 0.35],
    [14, 0.3],
  ] as const) {
    drum(place, at * step, volume)
  }
  for (const at of [2, 4, 5, 7, 10, 12, 13, 15]) {
    stick(place, at * step, at % 4 === 0 ? 0.14 : 0.08)
  }
}

export const stepsInABar = 16
