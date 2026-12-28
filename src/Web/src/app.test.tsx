import { screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { expect, test } from "vitest"

import { renderApp, signedIn } from "@/test/render-app"

const note = { id: "1", title: "Groceries", body: "Milk. Eggs.", createdAt: "2026-01-02T03:04:05Z" }

test("a signed-out visitor goes to sign-in, and comes back to the page they asked for", async () => {
  renderApp("/notes/1", { "GET /auth/session": { body: { signedIn: false, name: null } } })
  expect(await screen.findByRole("link", { name: "Sign in" })).toHaveAttribute("href", "/auth/login?returnUrl=%2Fnotes%2F1")
})

test("a failed sign-in is explained", async () => {
  renderApp("/sign-in?failed", { "GET /auth/session": { body: { signedIn: false, name: null } } })
  expect(await screen.findByRole("alert")).toHaveTextContent("You were not signed in")
})

test("a note can be written, and the list shows it", async () => {
  const user = userEvent.setup()
  let notes: unknown[] = []
  const { calls } = renderApp("/", {
    "GET /auth/session": signedIn,
    "GET /api/notes": () => ({ body: notes }),
    "POST /api/notes": () => {
      notes = [note]
      return { status: 201, body: note }
    },
  })

  expect(await screen.findByText(/No notes yet/)).toBeVisible()
  await user.click(screen.getByRole("button", { name: "New note" }))
  await user.type(await screen.findByLabelText("Title"), note.title)
  await user.type(screen.getByLabelText("Text"), note.body)
  await user.click(screen.getByRole("button", { name: "Save" }))

  expect(await screen.findByRole("link", { name: note.title })).toHaveAttribute("href", "/notes/1")
  const sent = calls.mock.calls.find(([, options]) => options?.method === "POST")?.[1]
  expect(sent).toMatchObject({ body: JSON.stringify({ title: note.title, body: note.body }), headers: { "X-Requested-With": "web" } })
})

test("an empty note is not sent", async () => {
  const user = userEvent.setup()
  const { calls } = renderApp("/", { "GET /auth/session": signedIn, "GET /api/notes": { body: [] } })
  await user.click(await screen.findByRole("button", { name: "New note" }))
  await user.click(await screen.findByRole("button", { name: "Save" }))
  expect(await screen.findByText("Give the note a title.")).toBeVisible()
  expect(calls.mock.calls.some(([, options]) => options?.method === "POST")).toBe(false)
})

test("a note that could not be saved stays in the form", async () => {
  const user = userEvent.setup()
  renderApp("/", { "GET /auth/session": signedIn, "GET /api/notes": { body: [] }, "POST /api/notes": { status: 400 } })
  await user.click(await screen.findByRole("button", { name: "New note" }))
  await user.type(await screen.findByLabelText("Title"), "Keep me")
  await user.type(screen.getByLabelText("Text"), "Please")
  await user.click(screen.getByRole("button", { name: "Save" }))
  expect(await screen.findByRole("alert")).toHaveTextContent("The note was not saved")
  expect(screen.getByLabelText("Title")).toHaveValue("Keep me")
})

test("a note opens with its analysis, and can be deleted", async () => {
  const user = userEvent.setup()
  const { router } = renderApp("/notes/1", {
    "GET /auth/session": signedIn,
    "GET /api/notes": { body: [] },
    "GET /api/notes/1": { body: note },
    "GET /api/notes/1/analysis": { body: { words: 2, sentences: 2, top_terms: ["milk", "eggs"] } },
    "DELETE /api/notes/1": { status: 204 },
  })
  expect(await screen.findByRole("heading", { name: note.title })).toBeVisible()
  expect(await screen.findByText(/2 words, 2 sentences. Most used: milk, eggs/)).toBeVisible()

  await user.click(screen.getByRole("button", { name: "Delete" }))
  await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Delete note" }))
  await waitFor(() => expect(router.state.location.pathname).toBe("/"))
})

test("a note still opens when the analysis service is down", async () => {
  const { calls } = renderApp("/notes/1", {
    "GET /auth/session": signedIn,
    "GET /api/notes/1": { body: note },
    "GET /api/notes/1/analysis": { status: 500 },
  })
  expect(await screen.findByText("The analysis is not available right now.")).toBeVisible()
  expect(screen.getByText(note.body)).toBeVisible()
  expect(calls.mock.calls.filter(([url]) => url === "/api/notes/1/analysis")).toHaveLength(1)
})

test("someone else's note, or a deleted one, is explained", async () => {
  renderApp("/notes/2", { "GET /auth/session": signedIn })
  expect(await screen.findByRole("heading", { name: "This note does not exist" })).toBeVisible()
})

test("when the session ends, the user signs in again", async () => {
  let open = true
  renderApp("/", {
    "GET /auth/session": () => ({ body: { signedIn: open, name: open ? "Ada" : null } }),
    "GET /api/notes": () => {
      open = false
      return { status: 401 }
    },
  })
  expect(await screen.findByRole("link", { name: "Sign in" })).toBeVisible()
})

test("an unknown address has its own page", async () => {
  renderApp("/nowhere", { "GET /auth/session": signedIn })
  expect(await screen.findByRole("heading", { name: "This page does not exist" })).toBeVisible()
})
