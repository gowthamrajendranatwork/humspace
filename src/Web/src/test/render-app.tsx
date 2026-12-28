import { QueryClientProvider } from "@tanstack/react-query"
import { render } from "@testing-library/react"
import { createMemoryRouter, RouterProvider } from "react-router"
import { vi } from "vitest"

import { routes } from "@/app"
import { Toaster } from "@/components/ui/toast"
import { createQueryClient } from "@/lib/api"

type Answer = { status?: number; body?: unknown }

export const signedIn: Answer = { body: { signedIn: true, name: "Ada" } }
export const signedOut: Answer = { body: { signedIn: false, name: null } }

/** Opens the real app at an address. `answers` stands in for the API: "GET /api/rooms" -> what it returns. */
export function renderApp(path: string, answers: Record<string, Answer | (() => Answer)>) {
  const calls = vi.fn<typeof fetch>(async (url, options) => {
    const request = `${options?.method ?? "GET"} ${String(url)}`
    // Unless a test says otherwise, nothing new has happened in a room since the last answer.
    const answer = answers[request] ?? { status: request.includes("?since=") ? 204 : 404 }
    const { status = 200, body } = typeof answer === "function" ? answer() : answer
    return new Response(body === undefined ? null : JSON.stringify(body), { status })
  })
  vi.stubGlobal("fetch", calls)
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  render(
    <QueryClientProvider client={createQueryClient()}>
      <Toaster>
        <RouterProvider router={router} />
      </Toaster>
    </QueryClientProvider>,
  )
  return { calls, router }
}
