import { screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { expect, test, vi } from "vitest"

import type { Room } from "@/lib/api"
import { renderApp, signedIn, signedOut } from "@/test/render-app"

const room: Room = {
  code: "KMTR",
  version: 3,
  closesAt: "2030-01-01T06:00:00Z",
  players: [
    { id: "1", name: "Asha", team: "red" },
    { id: "2", name: "Ravi", team: "blue" },
  ],
  me: null,
  isHost: false,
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
  expect(await screen.findByText("Show the codes on the big screen")).toBeVisible()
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

test("a scan of the red code asks only for a name", async () => {
  const user = userEvent.setup()
  const { router, calls } = renderApp("/join/KMTR/red", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: { ...room, players: [] } },
    [`PUT ${url}/me`]: { body: { ...room, version: 4, me: "1" } },
  })
  await user.type(await screen.findByLabelText("Your name"), " Asha ")
  await user.click(screen.getByRole("button", { name: "Join the Red team" }))
  await waitFor(() => expect(router.state.location.pathname).toBe("/room/KMTR"))
  expect(await screen.findByRole("heading", { name: "Asha" })).toBeVisible()
  expect(sentTo(calls, "PUT", `${url}/me`)).toEqual([{ name: "Asha", team: "red" }])
  expect(calls.mock.calls.find(([, options]) => options?.method === "PUT")?.[1]?.headers).toMatchObject({ "X-Requested-With": "web" })
})

test("a scan of the other team's code asks before moving", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/join/KMTR/blue", {
    "GET /auth/session": signedOut,
    [`GET ${url}`]: { body: { ...room, me: "1" } },
    [`PUT ${url}/me`]: { body: { ...room, version: 4, me: "1", players: [{ id: "1", name: "Asha", team: "blue" }] } },
  })
  expect(await screen.findByRole("heading", { name: "Asha, move to Blue?" })).toBeVisible()
  await user.click(screen.getByRole("button", { name: "Move to Blue" }))
  expect(await screen.findByText(/You are on the Blue team/)).toBeVisible()
  expect(sentTo(calls, "PUT", `${url}/me`)).toEqual([{ name: "Asha", team: "blue" }])
})

test("a scan of your own team's code goes straight to the room", async () => {
  const { router } = renderApp("/join/KMTR/red", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: { ...room, me: "1" } } })
  await waitFor(() => expect(router.state.location.pathname).toBe("/room/KMTR"))
})

test.each([
  [409, "This room is full"],
  [404, "This room has closed"],
  [500, "That did not work"],
])("joining that fails with %i says why", async (status, message) => {
  const user = userEvent.setup()
  renderApp("/room/KMTR", { "GET /auth/session": signedOut, [`GET ${url}`]: { body: room }, [`PUT ${url}/me`]: { status } })
  await user.type(await screen.findByLabelText("Your name"), "Mala")
  await user.click(screen.getByRole("radio", { name: "Blue" }))
  await user.click(screen.getByRole("button", { name: "Join the Blue team" }))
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

test("the TV shows a code for each team, and new players appear by themselves", async () => {
  let joined = false
  const { calls } = renderApp("/tv/kmtr", {
    [`GET ${url}`]: { body: { ...room, players: [] } },
    [`GET ${url}?since=3`]: () => (joined ? { body: { ...room, version: 4 } } : { status: 204 }),
  })
  expect(await screen.findByRole("img", { name: "Code to join the Red team" })).toBeVisible()
  expect(screen.getByRole("img", { name: "Code to join the Blue team" })).toBeVisible()
  expect(screen.getAllByText("Waiting for the first player")).toHaveLength(2)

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
