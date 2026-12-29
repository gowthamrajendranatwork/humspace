import { act, screen } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { beforeEach, expect, test, vi } from "vitest"

import type { Game, LastTurn, Room, Turn } from "@/lib/api"
import { soundFor } from "@/lib/sound-for"
import { sounds } from "@/lib/sounds"
import { speaker } from "@/lib/speaker"
import { renderApp } from "@/test/render-app"

const turn = { id: "t1", team: "red", actorId: "1", stage: "ready", seconds: 120, bonusSeconds: 60, usedMs: 0, passesLeft: 2, guessed: 0 } as Turn
const game = { id: "g1", ended: false, round: 2, turnsPerTeam: 2, turnInRound: 1, red: 0, blue: 0, turn, last: null } as unknown as Game
const room = { code: "KMTR", version: 1, players: [{ id: "1", name: "Asha", team: "red", onBreak: false }], game: null, queue: [], receivedAt: 0 } as unknown as Room
const during = (change: Partial<Turn>, last: Partial<LastTurn> | null = null) => ({ ...room, game: { ...game, turn: { ...turn, ...change }, last } }) as Room
const next = (last: Partial<LastTurn>) => during({ id: "t2" }, { turnId: "t1", movies: [], ...last })

test.each([
  ["join", room, { ...room, players: [...room.players, { id: "2" }] }],
  ["start", during({ stage: "shown" }), during({ stage: "acting" })],
  [null, during({ stage: "paused" }), during({ stage: "acting" })],
  [null, during({ stage: "acting" }), during({ stage: "claimed" })],
  ["intro", room, during({})],
  ["missed", during({ stage: "claimed" }), during({ stage: "acting" })],
  ["missed", during({ stage: "acting" }), during({ stage: "acting", passesLeft: 1 })],
  ["point", during({ stage: "claimed" }), during({ stage: "acting", guessed: 1 })],
  ["correct", during({ stage: "acting" }), next({ result: "guessed", points: 1 })],
  ["bonus", during({ stage: "acting" }), next({ result: "guessed", points: 2 })],
  ["correct", during({ stage: "acting" }), next({ result: "guessed", points: 2, manyMovies: true })],
  ["timeUp", during({ stage: "acting" }), next({ result: "timeUp" })],
  ["missed", during({ stage: "acting" }), next({ result: "skipped" })],
  [null, next({ result: "guessed" }), during({ stage: "paused" })],
  ["timeUp", during({ stage: "acting" }), { ...room, game: { ...game, ended: true, turn: null, last: { turnId: "t1", result: "timeUp" } } }],
  [null, during({ stage: "acting" }), { ...room, game: { ...game, ended: true, turn: null } }],
  [null, during({ stage: "acting" }), during({ stage: "acting", usedMs: 5000 })],
] as [string | null, Room, Room][])("%s is played at the right moment", (sound, before, now) => {
  expect(soundFor(before, now)).toBe(sound)
})

/** Counts the tones it is asked to make. jsdom cannot make sound. */
class QuietContext extends EventTarget {
  static touched = false
  static started = 0
  state = "suspended"
  currentTime = 0
  sampleRate = 10
  destination = {}
  resume() {
    this.state = QuietContext.touched ? "running" : "suspended"
    this.dispatchEvent(new Event("statechange"))
    return Promise.resolve()
  }
  node = () => {
    const change = { value: 0, setValueAtTime: vi.fn<() => void>(), exponentialRampToValueAtTime: vi.fn<() => void>() }
    return {
      frequency: change,
      Q: change,
      gain: change,
      connect: (to: unknown) => to,
      disconnect: vi.fn<() => void>(),
      start: () => (QuietContext.started += 1),
      stop: vi.fn<() => void>(),
    }
  }
  createOscillator = this.node
  createGain = this.node
  createBiquadFilter = this.node
  createBufferSource = this.node
  createDynamicsCompressor = this.node
  createBuffer = (_: number, length: number) => ({ getChannelData: () => new Float32Array(length) })
}

beforeEach(() => vi.stubGlobal("AudioContext", QuietContext))

test("the TV stays silent until someone touches it, then plays, and can be switched off", async () => {
  const user = userEvent.setup()
  renderApp("/tv/KMTR", { "GET /api/rooms/KMTR": { body: during({ stage: "acting", usedMs: 112_000 }) } })
  await user.click(await screen.findByRole("button", { name: "Turn on the sound" }))
  expect(QuietContext.started).toBe(0)

  QuietContext.touched = true
  await user.click(screen.getByRole("button", { name: "Turn on the sound" }))
  await act(() => new Promise((done) => setTimeout(done, 1300)))
  expect(QuietContext.started).toBeGreaterThan(20) // The rhythm and a tick.

  await user.click(screen.getByRole("button", { name: "Sound is on" }))
  expect(screen.getByRole("button", { name: "Sound is off" })).toBeVisible()
  expect(localStorage.getItem("sound")).toBe("off")
  const before = QuietContext.started
  speaker.play("winner")
  expect(QuietContext.started).toBe(before)

  await user.click(screen.getByRole("button", { name: "Sound is off" }))
  for (const name of Object.keys(sounds) as (keyof typeof sounds)[]) {
    const count = QuietContext.started
    speaker.play(name)
    expect(QuietContext.started).toBeGreaterThan(count)
  }
  const count = QuietContext.started
  speaker.startRoll(5)()
  expect(QuietContext.started).toBeGreaterThan(count)
})
