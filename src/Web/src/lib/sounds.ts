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

/** A room full of people: many voices that slide up together, with clapping and two whistles. */
function crowd(place: Place, after: number, seconds: number, volume: number) {
  const { ctx, at } = place
  const start = at + after
  const bus = ctx.createGain()
  bus.gain.setValueAtTime(0.0001, start)
  bus.gain.exponentialRampToValueAtTime(volume, start + 0.25)
  bus.gain.setValueAtTime(volume, start + seconds * 0.65)
  bus.gain.exponentialRampToValueAtTime(0.0001, start + seconds)
  bus.connect(place.out)
  // What makes a buzz sound like an open mouth that shouts "yeah".
  const mouths = [750, 1250, 2600].map((hz) => {
    const filter = ctx.createBiquadFilter()
    filter.type = "bandpass"
    filter.frequency.value = hz
    filter.Q.value = 3
    filter.connect(bus)
    return filter
  })
  for (let i = 0; i < 24; i++) {
    const hz = 170 + i * 14 + Math.random() * 20
    const from = start + Math.random() * 0.3
    const voice = ctx.createOscillator()
    voice.type = "sawtooth"
    voice.frequency.setValueAtTime(hz * 0.8, from)
    voice.frequency.exponentialRampToValueAtTime(hz * (1.2 + Math.random() * 0.3), from + 0.35)
    voice.frequency.exponentialRampToValueAtTime(hz * 0.9, start + seconds)
    const share = ctx.createGain()
    share.gain.value = 0.07
    voice.connect(share)
    mouths.forEach((mouth) => share.connect(mouth))
    voice.start(from)
    voice.stop(start + seconds)
  }
  noise(place, { hz: 1300, after, seconds, volume: volume * 0.5 })
  applause(place, after + 0.2, seconds - 0.2)
  for (const whistle of [0.35, 0.9]) {
    tone(place, { hz: 1700, to: 2700, after: after + whistle, seconds: 0.22, volume: volume * 0.12, shape: "sine" })
    tone(place, { hz: 2700, to: 1900, after: after + whistle + 0.2, seconds: 0.35, volume: volume * 0.12, shape: "sine" })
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
    crowd(p, 0.05, 3, 0.6)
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
    crowd(p, 0.05, 3.6, 0.8)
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
    crowd(p, 1.5, 5, 0.8)
  },
  /** Lights, camera, action: one hit for each word on the screen. */
  intro: (p: Place) => {
    for (const [after, hz] of [
      [0, 262],
      [0.9, 330],
      [1.8, 392],
    ] as const) {
      drum(p, after, 1)
      for (const part of [1, 1.5, 2]) {
        tone(p, { hz: hz * part, after, seconds: 0.7, volume: 0.16, shape: "sawtooth" })
      }
    }
    for (let i = 0; i < 12; i++) {
      drum(p, 2.25 + i * 0.07, 0.25 + i * 0.05)
    }
    melody(
      p,
      [
        [784, 2.25, 0.2],
        [1047, 2.45, 0.2],
        [1319, 2.65, 0.2],
        [1568, 2.95, 1],
      ],
      0.35,
    )
    drum(p, 2.95, 1)
  },
  /** The stage is free for the next actor. */
  next: (p: Place) => {
    tone(p, { hz: 300, to: 1200, seconds: 0.28, volume: 0.12, shape: "sine" })
    melody(
      p,
      [
        [659, 0.2, 0.18],
        [988, 0.36, 0.5],
      ],
      0.35,
    )
    drum(p, 0.36, 0.6)
  },
  /** It stops on a note that wants to go on. */
  oneMore: (p: Place) => {
    melody(
      p,
      [
        [523, 0, 0.18],
        [659, 0.2, 0.18],
        [784, 0.4, 0.3],
        [659, 0.7, 0.18],
        [784, 0.9, 0.5],
        [523, 1.6, 0.18],
        [659, 1.8, 0.18],
        [784, 2, 0.3],
        [880, 2.3, 0.18],
        [988, 2.5, 1.2],
      ],
      0.3,
    )
    for (const after of [0, 0.4, 0.7, 0.9, 1.6, 2, 2.3, 2.5]) {
      drum(p, after, 0.45)
    }
  },
}

export type Sound = keyof typeof sounds

/** A drum roll that grows until the end, when everyone knows whether the point counts. */
export function roll(place: Place, seconds: number) {
  const hits = Math.round(seconds / 0.06)
  for (let i = 0; i < hits; i++) {
    const grown = i / hits
    noise(place, { hz: 350 + grown * 350, after: i * 0.06, seconds: 0.09, volume: 0.25 + grown * 1.1 })
  }
  tone(place, { hz: 110, to: 330, seconds, volume: 0.12, shape: "sawtooth" })
}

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
