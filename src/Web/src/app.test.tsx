import { cleanup, screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { expect, test, vi } from "vitest"

import type { Game, RoomView, Turn } from "@/lib/api"
import { renderApp, signedIn, signedOut } from "@/test/render-app"

const room: RoomView = {
  code: "KMTR",
  version: 3,
  closesAt: "2030-01-01T06:00:00Z",
  players: [
    { id: "1", name: "Asha", team: "red", onBreak: false },
    { id: "2", name: "Ravi", team: "blue", onBreak: false },
  ],
  me: null,
  isHost: false,
  gamesLeft: null,
  game: null,
  queue: [],
  language: "tamil",
}
const turn: Turn = {
  id: "t1",
  team: "red",
  actorId: "1",
  stage: "ready",
  seconds: 120,
  bonusSeconds: 60,
  usedMs: 0,
  objectMs: null,
  movieId: null,
  title: null,
  letters: null,
  canSwap: false,
  manyMovies: false,
  passesLeft: 0,
  guessed: 0,
  lastGuessedId: null,
}
const game: Game = {
  id: "g1",
  ended: false,
  rounds: [1, 2],
  round: 2,
  turnsPerTeam: 2,
  turnInRound: 1,
  timersOff: false,
  red: 3,
  blue: 1,
  turn,
  last: null,
}
const url = "/api/rooms/KMTR"

const sentTo = (calls: ReturnType<typeof renderApp>["calls"], method: string, path: string) =>
  calls.mock.calls.filter(([to, options]) => to === path && options?.method === method).map(([, options]) => options?.body && JSON.parse(String(options.body)))

test("anyone can open the first page and join with a code", async () => {
  const user = userEvent.setup()
  const { router } = renderApp("/", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: room } })
  expect(await screen.findByRole("link", { name: "Host a game" })).toHaveAttribute("href", "/host")

  await user.type(screen.getByLabelText("Join with a code"), "km")
  await user.click(screen.getByRole("button", { name: "Go" }))
  expect(await screen.findByText("A room code has four letters.")).toBeVisible()
  await user.type(screen.getByLabelText("Join with a code"), "tr")
  await user.click(screen.getByRole("button", { name: "Go" }))
  await waitFor(() => expect(router.state.location.pathname).toBe("/room/KMTR"))
})

test("sharing uses the phone's menu, or copies the link where there is none", async () => {
  const user = userEvent.setup()
  const copied = vi.spyOn(navigator.clipboard, "writeText")
  renderApp("/", { "GET /auth/session": signedOut })
  await user.click(await screen.findByRole("button", { name: "Share this game" }))
  expect(await screen.findByText("Link copied")).toBeVisible()
  expect(copied).toHaveBeenCalledWith("http://localhost:3000/")

  const share = vi.fn<typeof navigator.share>().mockRejectedValueOnce(new DOMException("closed", "AbortError")).mockRejectedValueOnce(new Error("no"))
  Object.assign(navigator, { share })
  try {
    await user.click(screen.getByRole("button", { name: "Share this game" }))
    expect(screen.queryByText("The link could not be shared")).not.toBeInTheDocument()
    await user.click(screen.getByRole("button", { name: "Share this game" }))
    expect(await screen.findByText("The link could not be shared")).toBeVisible()
  } finally {
    delete (navigator as { share?: unknown }).share
  }
})

test("a signed-out host goes to sign-in, and comes back", async () => {
  renderApp("/host", { "GET /auth/session": signedOut })
  expect(await screen.findByRole("link", { name: "Sign in" })).toHaveAttribute("href", "/auth/login?returnUrl=%2Fhost")
})

test("a failed sign-in is explained", async () => {
  renderApp("/sign-in?failed", { "GET /auth/session": signedOut })
  expect(await screen.findByRole("alert")).toHaveTextContent("You were not signed in")
})

test("a new account types a tester code, then opens a room", async () => {
  const user = userEvent.setup()
  let right = false
  const { router, calls } = renderApp("/host", {
    "GET /auth/session": signedIn,
    "GET /api/account": { body: { name: "Ada", canHost: false, isOwner: false } },
    "POST /api/account/code": () => (right ? { body: { name: "Ada", canHost: true, isOwner: false } } : { status: 404 }),
    "GET /api/rooms": { body: [{ code: "BCDF", closesAt: room.closesAt }] },
    "POST /api/rooms": { body: { code: "KMTR", closesAt: room.closesAt } },
    [`GET ${url}`]: { body: { ...room, isHost: true } },
  })
  await user.type(await screen.findByLabelText("Tester code"), "ABCD-EFGH")
  await user.click(screen.getByRole("button", { name: "Use this code" }))
  expect(await screen.findByRole("alert")).toHaveTextContent("This code does not work")
  right = true
  await user.click(screen.getByRole("button", { name: "Use this code" }))
  expect(sentTo(calls, "POST", "/api/account/code")[1]).toEqual({ code: "ABCD-EFGH" })

  expect(await screen.findByRole("link", { name: /BCDF/ })).toHaveAttribute("href", "/room/BCDF")
  await user.click(screen.getByRole("button", { name: "Open a room" }))
  await waitFor(() => expect(router.state.location.pathname).toBe("/room/KMTR"))
  expect(await screen.findByText("Show the code on the big screen")).toBeVisible()
})

test("too many open rooms is explained", async () => {
  const user = userEvent.setup()
  renderApp("/host", {
    "GET /auth/session": signedIn,
    "GET /api/account": { body: { name: "Ada", canHost: true, isOwner: true } },
    "GET /api/rooms": { body: [] },
    "POST /api/rooms": { status: 409 },
  })
  await user.click(await screen.findByRole("button", { name: "Open a room" }))
  expect(await screen.findByRole("alert")).toHaveTextContent("three rooms open")
  expect(screen.getByRole("link", { name: "Hosts and tester codes" })).toHaveAttribute("href", "/owner")
})

test("a name and a tap on a team are enough to join, also with an old code that names a team", async () => {
  const user = userEvent.setup()
  const { router, calls } = renderApp("/join/KMTR/red", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: { ...room, players: [] } },
    [`PUT ${url}/me`]: { body: { ...room, version: 4, me: "1" } },
  })
  await user.type(await screen.findByLabelText("Your name"), " Asha ")
  await user.keyboard("{Enter}") // Joins no team by accident.
  await user.click(screen.getByRole("button", { name: "Join Red" }))
  await waitFor(() => expect(router.state.location.pathname).toBe("/room/KMTR"))
  expect(await screen.findByRole("heading", { name: "Asha" })).toBeVisible()
  expect(sentTo(calls, "PUT", `${url}/me`)).toEqual([{ name: "Asha", team: "red" }])
  expect(calls.mock.calls.find(([, options]) => options?.method === "PUT")?.[1]?.headers).toMatchObject({ "X-Requested-With": "web" })
})

test("a player can move to the other team", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: { ...room, me: "1" } },
    [`PUT ${url}/me`]: { body: { ...room, version: 4, me: "1", players: [{ id: "1", name: "Asha", team: "blue" }] } },
  })
  await user.click(await screen.findByRole("button", { name: "Change name or team" }))
  await user.click(await screen.findByRole("button", { name: "Move to Blue" }))
  expect(await screen.findByText(/Blue team\. Waiting/)).toBeVisible()
  expect(sentTo(calls, "PUT", `${url}/me`)).toEqual([{ name: "Asha", team: "blue" }])
})

test.each([
  [409, "Teams stay the same during a game"],
  [404, "This room has closed"],
  [500, "That did not work"],
])("joining that fails with %i says why", async (status, message) => {
  const user = userEvent.setup()
  renderApp("/room/KMTR", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: room }, [`PUT ${url}/me`]: { status } })
  await user.type(await screen.findByLabelText("Your name"), "Mala")
  await user.click(screen.getByRole("button", { name: "Join Blue" }))
  expect(await screen.findByRole("alert")).toHaveTextContent(message)
  expect(screen.getByLabelText("Your name")).toHaveValue("Mala")
})

test("a player can change their name, and leave", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: { ...room, me: "1" } },
    [`PUT ${url}/me`]: { body: { ...room, version: 4, me: "1", players: [{ id: "1", name: "Asha K", team: "red" }] } },
    [`DELETE ${url}/players/1`]: { status: 200 },
  })
  await user.click(await screen.findByRole("button", { name: "Change name or team" }))
  await user.type(await screen.findByLabelText("Your name"), " K")
  await user.click(screen.getByRole("button", { name: "Save" }))
  expect(await screen.findByRole("heading", { name: "Asha K" })).toBeVisible()

  await user.click(screen.getByRole("button", { name: "Change name or team" }))
  await user.click(await screen.findByRole("button", { name: "Leave the room" }))
  await waitFor(() => expect(sentTo(calls, "DELETE", `${url}/players/1`)).toHaveLength(1))
})

test("the host can remove a player and close the room", async () => {
  const user = userEvent.setup()
  const { router, calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedIn,
    "GET /api/account": { body: { name: "Ada", canHost: true, isOwner: false } },
    "GET /api/rooms": { body: [] },
    [`GET ${url}`]: { body: { ...room, isHost: true } },
    [`DELETE ${url}/players/2`]: {},
    [`DELETE ${url}`]: {},
  })
  await user.click(await screen.findByRole("button", { name: "Remove Ravi" }))
  await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Remove" }))
  await waitFor(() => expect(sentTo(calls, "DELETE", `${url}/players/2`)).toHaveLength(1))

  await user.click(screen.getByRole("button", { name: "Close the room" }))
  await user.click(await screen.findByRole("button", { name: "Close for everyone" }))
  await waitFor(() => expect(router.state.location.pathname).toBe("/host"))
})

test("players see no host tools", async () => {
  renderApp("/room/KMTR", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: { ...room, me: "1" } } })
  expect(await screen.findByRole("heading", { name: "Asha" })).toBeVisible()
  expect(screen.queryByRole("button", { name: /Remove|Close the room/ })).not.toBeInTheDocument()
})

test("the TV shows one code, and new players appear by themselves", async () => {
  let joined = false
  const { calls } = renderApp("/tv/kmtr", {
    [`GET ${url}`]: { body: { ...room, players: [] } },
    [`GET ${url}?since=3`]: () => (joined ? { body: { ...room, version: 4 } } : { status: 204 }),
  })
  expect(await screen.findByRole("img", { name: "Code to join the game" })).toBeVisible()

  await waitFor(() => expect(calls.mock.calls.some(([to]) => to === `${url}?since=3`)).toBe(true), { timeout: 2500 })
  joined = true
  expect(await screen.findByText("Asha", undefined, { timeout: 2500 })).toBeVisible()
})

test("a screen keeps what it had while the network is gone, and says so", async () => {
  let down = false
  renderApp("/tv/KMTR", {
    [`GET ${url}`]: { body: room },
    [`GET ${url}?since=3`]: () => ({ status: down ? 503 : 204 }),
  })
  expect(await screen.findByText("Asha")).toBeVisible()
  down = true
  expect(await screen.findByText("Reconnecting…", undefined, { timeout: 5000 })).toBeVisible()
  expect(screen.getByText("Asha")).toBeVisible()
  down = false
  await waitFor(() => expect(screen.queryByText("Reconnecting…")).not.toBeInTheDocument(), { timeout: 6000 })
}, 15_000)

test("when the host closes the room, the TV asks for a new code", async () => {
  renderApp("/tv/KMTR", { [`GET ${url}`]: { body: room }, [`GET ${url}?since=3`]: { status: 404 } })
  expect(await screen.findByText("Asha")).toBeVisible()
  expect(await screen.findByRole("link", { name: "Type a new code" }, { timeout: 2500 })).toHaveAttribute("href", "/tv")
})

test("a wrong code on a phone, and too many of them, are explained", async () => {
  renderApp("/room/NOPE", { "GET /auth/session": signedOut })
  expect(await screen.findByRole("heading", { name: "There is no open room with this code" })).toBeVisible()
})

test("too many wrong codes are explained", async () => {
  renderApp("/room/NOPE", { "GET /auth/session": signedOut, "GET /api/rooms/NOPE": { status: 429 } })
  expect(await screen.findByRole("heading", { name: "Too many wrong codes" })).toBeVisible()
})

test("the owner creates a code, ends one, and switches a host off", async () => {
  const user = userEvent.setup()
  const host = { id: "h1", name: "Mala", email: "mala@example.com", kind: "tester", disabled: false }
  const code = { id: "c1", label: "Cousins", uses: 1, maxUses: 5, expiresAt: room.closesAt, works: true }
  const { calls } = renderApp("/owner", {
    "GET /auth/session": signedIn,
    "GET /api/owner/hosts": { body: [host, { ...host, id: "h2", name: "Kumar", kind: "guest" }] },
    "GET /api/owner/codes": { body: [code, { ...code, id: "c2", label: "Old", works: false }] },
    "POST /api/owner/codes": { body: { code: "ABCD-EFGH", details: code } },
    "DELETE /api/owner/codes/c1": {},
    "PUT /api/owner/hosts/h1": { body: host },
  })
  await user.type(await screen.findByLabelText("Who is it for?"), "Neighbours")
  await user.click(screen.getByRole("button", { name: "Create the code" }))
  expect(await screen.findByText("ABCD-EFGH")).toBeVisible()
  expect(sentTo(calls, "POST", "/api/owner/codes")).toEqual([{ label: "Neighbours", maxUses: 1, daysValid: 7 }])

  expect(screen.queryByRole("button", { name: "End now: Old" })).not.toBeInTheDocument()
  await user.click(screen.getByRole("button", { name: "End now: Cousins" }))
  await user.click(screen.getByRole("button", { name: "Switch off: Mala" }))
  await waitFor(() => expect(sentTo(calls, "PUT", "/api/owner/hosts/h1")).toEqual([{ kind: "tester", disabled: true }]))
  expect(sentTo(calls, "DELETE", "/api/owner/codes/c1")).toHaveLength(1)
  expect(screen.getByRole("button", { name: "Let them host: Kumar" })).toBeVisible()
})

test("other people do not see the owner's page", async () => {
  renderApp("/owner", { "GET /auth/session": signedIn, "GET /api/owner/hosts": { status: 403 }, "GET /api/owner/codes": { status: 403 } })
  expect(await screen.findByRole("heading", { name: "This page is for the owner of the site" })).toBeVisible()
})

test("when the session ends, the host signs in again", async () => {
  let open = true
  renderApp("/host", {
    "GET /auth/session": () => (open ? signedIn : signedOut),
    "GET /api/account": () => {
      open = false
      return { status: 401 }
    },
  })
  expect(await screen.findByRole("link", { name: "Sign in" })).toBeVisible()
})

test("an unknown address has its own page", async () => {
  renderApp("/nowhere", { "GET /auth/session": signedOut })
  expect(await screen.findByRole("heading", { name: "This page does not exist" })).toBeVisible()
})

/** A room in the middle of a turn, as one device sees it. */
const during = (change: Partial<Turn>, more: Partial<RoomView> = {}): RoomView => ({ ...room, game: { ...game, turn: { ...turn, ...change } }, ...more })
const acting = { stage: "acting", movieId: "m1", usedMs: 30_000 } as const
const moves = `${url}/game/turns/t1`

test("the actor looks at the movie, swaps it, starts, and says they got it", async () => {
  const user = userEvent.setup()
  const answers = [
    during({ stage: "shown", movieId: "m0", title: "ரோஜா", canSwap: true }, { version: 4, me: "1" }),
    during({ stage: "shown", movieId: "m1", title: "கில்லி" }, { version: 5, me: "1" }),
    during({ ...acting, title: "கில்லி" }, { version: 6, me: "1" }),
    during({ ...acting, stage: "claimed", objectMs: 10_000, title: "கில்லி" }, { version: 7, me: "1" }),
  ]
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: during({}, { me: "1" }) },
    [`POST ${moves}`]: () => ({ body: answers.shift() }),
  })
  await user.click(await screen.findByRole("button", { name: "Show my movie" }))
  expect(await screen.findByRole("heading", { name: "ரோஜா" })).toBeVisible()
  await user.click(screen.getByRole("button", { name: /give me another/ }))
  expect(await screen.findByRole("heading", { name: "கில்லி" })).toBeVisible()
  expect(screen.queryByRole("button", { name: /give me another/ })).not.toBeInTheDocument()
  await user.click(screen.getByRole("button", { name: "Start" }))
  expect(await screen.findByText("1:30")).toBeVisible()
  await user.click(screen.getByRole("button", { name: "They got it!" }))
  expect(await screen.findByText(/can object for 10 more seconds/)).toBeVisible()
  expect(sentTo(calls, "POST", moves)).toEqual([
    { move: "show", movieId: null },
    { move: "swap", movieId: "m0" },
    { move: "start", movieId: "m1" },
    { move: "theyGotIt", movieId: "m1" },
  ])
})

test("a referee sees the movie, and the tap names it", async () => {
  const user = userEvent.setup()
  const last = { turnId: "t1", team: "red", actor: "Asha", result: "guessed", decidedBy: "rivals", points: 2, title: null, canUndo: true } as const
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: during({ ...acting, title: "கில்லி" }, { me: "2" }) },
    [`POST ${moves}`]: { body: { ...room, version: 4, me: "2", game: { ...game, red: 5, last, turn: { ...turn, id: "t2", team: "blue", actorId: "2" } } } },
  })
  expect(await screen.findByRole("heading", { name: "கில்லி" })).toBeVisible()
  await user.click(screen.getByRole("button", { name: "Got it" }))
  expect(await screen.findByText("Red got it! 2 points.")).toBeVisible()
  expect(screen.getByRole("heading", { name: "It's your turn to act" })).toBeVisible()
  expect(sentTo(calls, "POST", moves)).toEqual([{ move: "gotIt", movieId: "m1" }])
})

test("a referee can object to the actor", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: during({ ...acting, stage: "claimed", objectMs: 8000, title: "கில்லி" }, { me: "2" }) },
    [`POST ${moves}`]: { body: during({ ...acting, title: "கில்லி" }, { version: 4, me: "2" }) },
  })
  await user.click(await screen.findByRole("button", { name: "Not yet" }))
  expect(await screen.findByRole("button", { name: "Got it" })).toBeVisible()
  expect(sentTo(calls, "POST", moves)).toEqual([{ move: "notYet", movieId: "m1" }])
})

test("a teammate can take the turn, and take a break", async () => {
  const user = userEvent.setup()
  const players = [...room.players, { id: "3", name: "Mala", team: "red", onBreak: false }, { id: "4", name: "Bala", team: "red", onBreak: true }] as RoomView["players"]
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: during({}, { me: "3", players }) },
    [`POST ${moves}`]: { body: during({}, { me: "3", players }) },
    [`PUT ${url}/players/3/break`]: {},
  })
  await user.click(await screen.findByRole("button", { name: "I'll act instead" }))
  await user.click(screen.getByRole("button", { name: "Choose someone else" }))
  await user.click(await screen.findByRole("button", { name: "Bala (on a break)" }))
  await waitFor(() => expect(sentTo(calls, "POST", moves).map((m) => m.playerId)).toEqual(["3", "4"]))
  await user.click(await screen.findByRole("button", { name: "Mala takes a break" }))
  await waitFor(() => expect(sentTo(calls, "PUT", `${url}/players/3/break`)).toEqual([{ onBreak: true }]))
  expect(screen.queryByRole("button", { name: "Ravi takes a break" })).not.toBeInTheDocument()
})

test.each([
  ["1", "shown", "Take your time. The clock starts when you tap Start."],
  ["1", "paused", "The host paused the game"],
  ["3", "shown", "Asha is looking at the movie"],
  ["3", "acting", "What is Asha acting?"],
  ["3", "claimed", "Asha says you got it!"],
  ["3", "paused", "The host paused the game"],
  ["2", "ready", "Asha gets ready"],
  ["2", "paused", "The host paused the game"],
  [null, "acting", "Asha is acting"],
] as const)("player %s during %s sees what to do", async (me, stage, text) => {
  const players = [...room.players, { id: "3", name: "Mala", team: "red", onBreak: false }] as RoomView["players"]
  renderApp("/room/KMTR", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: during({ ...acting, stage, objectMs: stage === "claimed" ? 5000 : null }, { me, players }) } })
  expect(await screen.findByText(text)).toBeVisible()
})

test("the host starts a game, and sees how many are left", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedIn,
    [`GET ${url}`]: { body: { ...room, isHost: true, gamesLeft: 1 } },
    [`POST ${url}/game`]: { body: during({}, { version: 4, isHost: true }) },
  })
  expect(await screen.findByText("1 game left today")).toBeVisible()
  await user.click(screen.getByRole("checkbox", { name: /Warm-up/ }))
  await user.click(screen.getByRole("checkbox", { name: /Beat the clock/ }))
  await user.click(screen.getByRole("checkbox", { name: /Rapid fire/ }))
  expect(screen.getByRole("button", { name: "Start the game" })).toBeDisabled()
  await user.click(screen.getByRole("checkbox", { name: /Beat the clock/ }))
  await user.click(screen.getByRole("checkbox", { name: /without timers/ }))
  await user.click(screen.getByRole("button", { name: "Start the game" }))
  expect(await screen.findByText("Host controls")).toBeVisible()
  expect(sentTo(calls, "POST", `${url}/game`)).toEqual([{ rounds: [2], timersOff: true }])
})

test.each([
  [{ gamesLeft: 0 }, "You have no games left today"],
  [{ players: room.players.slice(0, 1) }, "The Blue team needs a player first."],
])("why a game cannot start is explained", async (change, text) => {
  renderApp("/room/KMTR", { "GET /auth/session": signedIn, [`GET ${url}`]: { body: { ...room, isHost: true, ...change } } })
  expect(await screen.findByText(new RegExp(text))).toBeVisible()
  expect(screen.getByRole("button", { name: "Start the game" })).toBeDisabled()
})

test("the host controls mark, pause, undo, change settings and end", async () => {
  const user = userEvent.setup()
  const last = { turnId: "t0", team: "blue", actor: "Ravi", result: "timeUp", decidedBy: "clock", points: 0, title: "ரோஜா", canUndo: true } as const
  const now = { ...during(acting, { isHost: true }), game: { ...game, last, turn: { ...turn, ...acting } } }
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedIn,
    [`GET ${url}`]: { body: now },
    [`POST ${moves}`]: { body: now },
    [`POST ${url}/game/turns/t0`]: { body: now },
    [`PUT ${url}/game`]: { body: now },
    [`DELETE ${url}/game`]: { body: { ...room, version: 9, isHost: true, game: { ...game, ended: true, turn: null } } },
  })
  await user.click(await screen.findByText("Host controls"))
  for (const name of ["Mark correct", "Pause", "Skip this turn", "Undo last result", "Turn timers off", "One turn less"]) {
    await user.click(screen.getByRole("button", { name }))
  }
  expect(sentTo(calls, "POST", moves).map((m) => m.move)).toEqual(["gotIt", "pause", "skip"])
  expect(sentTo(calls, "POST", `${url}/game/turns/t0`)).toEqual([{ move: "undo" }])
  expect(sentTo(calls, "PUT", `${url}/game`)).toEqual([
    { timersOff: true, turnsPerTeam: 2 },
    { timersOff: false, turnsPerTeam: 1 },
  ])
  await user.click(screen.getByRole("button", { name: "End the game" }))
  await user.click(await screen.findByRole("button", { name: "End now" }))
  expect(await screen.findByRole("heading", { name: "Red wins!" })).toBeVisible()
  expect(screen.getByRole("button", { name: "Play again" })).toBeEnabled()
})

/** What a TV that is already open hears next. */
const andThen = (before: object, after: object) => ({
  [`GET ${url}`]: { body: before },
  [`GET ${url}?since=3`]: { body: { ...after, version: 4 } },
  [`GET ${url}?since=4`]: { status: 204 },
})

test.each([
  [during({ stage: "ready" }), "Next actor"],
  [during({ stage: "ready", actorId: null }), "Who acts next?"],
  [during({ stage: "shown" }), "Looking at the movie"],
  [during({ ...acting, usedMs: 115_000 }), "What is Asha acting?"],
  [during({ ...acting, stage: "claimed", objectMs: 7000 }), "Got it?"],
  [during({ ...acting, stage: "paused" }), "Paused"],
  [{ ...room, game: { ...game, ended: true, turn: null, red: 1 } }, "It's a draw!"],
])("the TV says what is going on", async (body, text) => {
  renderApp("/tv/KMTR", { [`GET ${url}`]: { body } })
  expect(await screen.findByText(text)).toBeVisible()
})

test.each([
  [{ result: "guessed", decidedBy: "host", points: 1 }, "Red got it! 1 point. Marked correct by the host."],
  [{ result: "guessed", decidedBy: "actor", points: 2 }, "Red got it! 2 points. Asha said so, and nobody objected."],
  [{ result: "timeUp", decidedBy: "clock", title: "ரோஜா" }, "Time is up for Asha. The movie was ரோஜா."],
  [{ result: "skipped", decidedBy: "actor" }, "Asha gave up."],
  [{ result: null, decidedBy: null }, "The host skipped a turn of Red."],
])("the TV says who decided", async (change, text) => {
  const last = { turnId: "t0", team: "red", actor: "Asha", points: 0, title: null, canUndo: true, ...change }
  renderApp("/tv/KMTR", andThen({ ...room, game }, { ...room, game: { ...game, last } }))
  expect(await screen.findByText(text, undefined, { timeout: 2500 })).toBeVisible()
})

test("points and the next actor come after the result", async () => {
  const last = { turnId: "t0", team: "red", actor: "Asha", result: "guessed", decidedBy: "actor", points: 2 }
  renderApp("/tv/KMTR", andThen({ ...room, game }, { ...room, game: { ...game, red: 2, last } }))
  expect(await screen.findByText("No objections", undefined, { timeout: 2500 })).toBeVisible()
  expect(screen.queryByText("Next actor")).not.toBeInTheDocument()
  expect(screen.queryByText("2")).not.toBeInTheDocument()
  expect(await screen.findByText("2", undefined, { timeout: 2500 })).toBeVisible()
  expect(await screen.findByText("Next actor", undefined, { timeout: 6000 })).toBeVisible()
}, 12_000)

test("a new game opens with a show, and the next actor hears it in time", async () => {
  renderApp("/tv/KMTR", andThen(room, { ...room, game }))
  expect(await screen.findByText("Action!", undefined, { timeout: 2500 })).toBeVisible()
  cleanup()
  renderApp("/tv/KMTR", { [`GET ${url}`]: { body: { ...room, game: { ...game, nextActorId: "2", turn: { ...game.turn, ...acting } } } } })
  expect(await screen.findByText("Ravi")).toBeVisible()
  cleanup()
  renderApp("/room/KMTR", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: { ...room, me: "2", game: { ...game, nextActorId: "2" } } } })
  expect(await screen.findByText("You're next!")).toBeVisible()
})

const rapid = { ...acting, manyMovies: true, passesLeft: 2 } as const

test("in rapid fire a new movie takes the place of the last one, and a second tap does not hit it", async () => {
  const user = userEvent.setup()
  const answers = [
    during({ ...rapid, movieId: "m2", title: "கில்லி", guessed: 1 }, { version: 4, me: "1" }),
    during({ ...rapid, movieId: "m3", title: "ரோஜா", guessed: 1, passesLeft: 0 }, { version: 5, me: "1" }),
  ]
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: during({ ...rapid, title: "பாபா" }, { me: "1" }) },
    [`POST ${moves}`]: () => ({ body: answers.shift() }),
  })
  await waitFor(() => expect(screen.getByRole("button", { name: "They got it!" })).toBeEnabled(), { timeout: 3000 })
  await user.click(screen.getByRole("button", { name: "They got it!" }))
  expect(await screen.findByRole("heading", { name: "கில்லி" })).toBeVisible()
  expect(screen.getByText("1 guessed so far")).toBeVisible()
  expect(screen.getByRole("button", { name: "They got it!" })).toBeDisabled()
  await waitFor(() => expect(screen.getByRole("button", { name: /2 passes left/ })).toBeEnabled(), { timeout: 3000 })
  await user.click(screen.getByRole("button", { name: /2 passes left/ }))
  expect(await screen.findByRole("button", { name: /0 passes left/ })).toBeDisabled()
  expect(sentTo(calls, "POST", moves)).toEqual([
    { move: "theyGotIt", movieId: "m1" },
    { move: "skip", movieId: "m2" },
  ])
})

test.each([
  [{ lastGuessedId: "m7" }, null, "t1", "m7"],
  [{}, { turnId: "t0", canUndo: true, movies: [{ id: "m5", title: "பாபா", guessed: true }] }, "t0", "m5"],
])("the host takes back one point in rapid fire", async (now, last, turnId, movieId) => {
  const user = userEvent.setup()
  const body = {
    ...room,
    isHost: true,
    game: { ...game, turn: { ...turn, ...rapid, ...now }, last: last && { team: "blue", actor: "Ravi", result: "guessed", decidedBy: "rivals", points: 1, title: null, manyMovies: true, ...last } },
  }
  const path = `${url}/game/turns/${turnId}`
  const { calls } = renderApp("/room/KMTR", { "GET /auth/session": signedIn, [`GET ${url}`]: { body }, [`POST ${path}`]: { body } })
  await user.click(await screen.findByText("Host controls"))
  await user.click(screen.getByRole("button", { name: "Take back last point" }))
  expect(sentTo(calls, "POST", path)).toEqual([{ move: "undo", movieId }])
})

test("after rapid fire, the TV lists the movies", async () => {
  const movies = [
    { id: "1", title: "கில்லி", guessed: true },
    { id: "2", title: "பாபா", guessed: false },
    { id: "3", title: "ரோஜா", guessed: true },
  ]
  const last = { turnId: "t0", team: "red", actor: "Asha", result: "timeUp", decidedBy: "clock", points: 2, title: null, canUndo: true, manyMovies: true, movies }
  renderApp("/tv/KMTR", andThen({ ...room, game }, { ...room, game: { ...game, last } }))
  expect(await screen.findByText("Red got 2 movies: கில்லி, ரோஜா. Not guessed: பாபா.", undefined, { timeout: 2500 })).toBeVisible()
  expect(screen.getByText(/✗ பாபா/)).toBeVisible()
})

const movieList = [
  { id: "a", title: "எந்திரன்", letters: "Enthiran", year: 2010 },
  { id: "b", title: "கில்லி", letters: "Ghilli", year: 2004 },
  { id: "c", title: "சந்திரமுகி", letters: "Chandramukhi", year: 2005 },
]

test("a player finds a movie in either script, or types their own, and removes one", async () => {
  const user = userEvent.setup()
  const queued = [{ id: "q1", title: "எந்திரன்", mine: true }]
  let status = 200
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: { ...room, me: "1" } },
    "GET /api/movies?language=tamil": { body: movieList },
    [`POST ${url}/queue`]: () => ({ status, body: { ...room, version: 4, me: "1", queue: queued } }),
    [`DELETE ${url}/queue/q1`]: { body: { ...room, version: 5, me: "1" } },
  })
  expect(await screen.findByRole("heading", { name: "Tamil movies for Blue to act" })).toBeVisible()
  const input = screen.getByLabelText("Add a movie")
  const options = screen.getByRole.bind(screen, "list", { name: "Movies to add" })

  await user.type(input, "endhir")
  await user.click(await within(options()).findByRole("button", { name: /எந்திரன்/ }))
  await waitFor(() => expect(input).toHaveValue(""))
  expect(screen.getByRole("list", { name: "Waiting for Blue" })).toHaveTextContent("எந்திரன்")

  await user.type(input, "கில்")
  expect(await within(options()).findByRole("button", { name: /Ghilli/ })).toBeVisible()
  await user.clear(input)
  await user.type(input, "Our own film")
  status = 409
  await user.click(within(options()).getByRole("button", { name: /as you typed it/ }))
  expect(await screen.findByText(/already has that movie/)).toBeVisible()
  expect(input).toHaveValue("Our own film")
  expect(sentTo(calls, "POST", `${url}/queue`)).toEqual([{ movieId: "a" }, { title: "Our own film" }])

  await user.click(screen.getByRole("button", { name: "Remove எந்திரன்" }))
  await waitFor(() => expect(screen.queryByRole("list", { name: "Waiting for Blue" })).not.toBeInTheDocument())
})

test("a player with twenty movies has to remove one first", async () => {
  const queue = Array.from({ length: 20 }, (_, i) => ({ id: `q${i}`, title: `Film ${i}`, mine: true }))
  renderApp("/room/KMTR", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: during({}, { me: "2", queue }) } })
  expect(await screen.findByText(/You added 20 movies/)).toBeVisible()
  expect(screen.queryByLabelText("Add a movie")).not.toBeInTheDocument()
})

test("the first page leads to the privacy page", async () => {
  const user = userEvent.setup()
  renderApp("/", { "GET /auth/session": signedOut })
  await user.click(await screen.findByRole("link", { name: "Privacy" }))
  expect(await screen.findByRole("heading", { name: "Privacy", level: 1 })).toBeVisible()
  expect(screen.getByText(/You need no account/)).toBeVisible()
  expect(screen.getByRole("link", { name: /@/ })).toHaveAttribute("href", expect.stringMatching(/^mailto:/))
})

test("a phone can hide the English letters, and remembers it", async () => {
  const user = userEvent.setup()
  localStorage.clear()
  const answers = { "GET /auth/session": signedOut, [`GET ${url}`]: { body: during({ ...acting, title: "கில்லி", letters: "Ghilli" }, { me: "2" }) } }
  renderApp("/room/KMTR", answers)
  expect(await screen.findByText("Ghilli")).toBeVisible()
  await user.click(screen.getByRole("button", { name: "Hide English letters" }))
  expect(screen.queryByText("Ghilli")).not.toBeInTheDocument()
  cleanup()
  renderApp("/room/KMTR", answers)
  await user.click(await screen.findByRole("button", { name: "Show in English letters" }))
  expect(screen.getByText("Ghilli")).toBeVisible()
})

test("the host chooses the language of the movies", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/room/KMTR", {
    "GET /auth/session": signedIn,
    [`GET ${url}`]: { body: { ...room, me: "1", isHost: true } },
    [`PUT ${url}/language`]: { body: { ...room, version: 4, me: "1", isHost: true, language: "english" } },
  })
  expect(await screen.findByRole("radio", { name: "Tamil" })).toBeChecked()
  await user.click(screen.getByRole("radio", { name: "English" }))
  expect(await screen.findByRole("heading", { name: "English movies for Blue to act" })).toBeVisible()
  expect(sentTo(calls, "PUT", `${url}/language`)).toEqual([{ language: "english" }])
})

test("the host hands a turn to another player", async () => {
  const user = userEvent.setup()
  const players = [...room.players, { id: "3", name: "Mala", team: "red", onBreak: false }] as RoomView["players"]
  const body = during(acting, { isHost: true, players })
  const { calls } = renderApp("/room/KMTR", { "GET /auth/session": signedIn, [`GET ${url}`]: { body }, [`POST ${moves}`]: { body } })
  await user.click(await screen.findByText("Host controls"))
  await user.click(screen.getByRole("button", { name: "Change the actor" }))
  await user.click(await screen.findByRole("button", { name: "Mala" }))
  await waitFor(() => expect(sentTo(calls, "POST", moves)).toEqual([{ move: "giveTo", movieId: "m1", playerId: "3" }]))
})
