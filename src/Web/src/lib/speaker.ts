import { beat, roll, sounds, stepsInABar, type Sound } from "@/lib/sounds"

const key = "sound"

/** "blocked" until someone touches the screen once: browsers let no page make a sound before that. */
export type SpeakerState = "on" | "off" | "blocked" | "none"

let context: AudioContext | undefined
let out: AudioNode | undefined
let muted = localStorage.getItem(key) === "off"
const listeners = new Set<() => void>()
const tell = () => listeners.forEach((listener) => listener())

function open() {
  if (!context && typeof AudioContext !== "undefined") {
    context = new AudioContext()
    context.addEventListener("statechange", tell)
    // Keeps the loudest moments, with applause over a melody, from crackling.
    out = context.createDynamicsCompressor()
    out.connect(context.destination)
  }
  return context
}

export const speaker = {
  subscribe(listener: () => void) {
    listeners.add(listener)
    return () => void listeners.delete(listener)
  },

  state(): SpeakerState {
    if (typeof AudioContext === "undefined") {
      return "none"
    }
    return muted ? "off" : context?.state === "running" ? "on" : "blocked"
  },

  /** Works right away on a page that someone has touched, and otherwise does nothing. */
  wake() {
    void open()
      ?.resume()
      .catch(() => undefined)
  },

  toggle() {
    // The first press after a reload only has to unblock the sound, not switch it off.
    muted = speaker.state() === "on"
    localStorage.setItem(key, muted ? "off" : "on")
    speaker.wake()
    tell()
  },

  play(sound: Sound) {
    if (context && out && speaker.state() === "on") {
      sounds[sound]({ ctx: context, out, at: context.currentTime + 0.02 })
    }
  },

  /** A drum roll that the returned function cuts off, because someone objected. */
  startRoll(seconds: number) {
    if (!context || !out || speaker.state() !== "on") {
      return () => undefined
    }
    const volume = context.createGain()
    volume.connect(out)
    roll({ ctx: context, out: volume, at: context.currentTime + 0.02 }, seconds)
    return () => volume.disconnect()
  },

  /** Plays the rhythm until the returned function is called. */
  startBeat(fast: boolean) {
    const step = fast ? 0.105 : 0.14
    let volume: GainNode | undefined
    let next = 0
    // Asks often and writes each bar just before it is due, because timers in a browser are not exact.
    const timer = setInterval(() => {
      if (!context || !out || speaker.state() !== "on") {
        volume?.disconnect()
        volume = undefined
        return
      }
      if (!volume) {
        volume = context.createGain()
        volume.gain.value = 0.45
        volume.connect(out)
        next = context.currentTime + 0.1
      }
      if (next - context.currentTime < 0.4) {
        next = Math.max(next, context.currentTime + 0.02)
        beat({ ctx: context, out: volume, at: next }, step)
        next += step * stepsInABar
      }
    }, 100)
    return () => {
      clearInterval(timer)
      volume?.disconnect()
    }
  },
}
