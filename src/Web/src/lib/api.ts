import { QueryCache, QueryClient, MutationCache, queryOptions } from "@tanstack/react-query"

export type Session = { signedIn: boolean; name: string | null }
export type Note = { id: string; title: string; body: string; createdAt: string }
export type NewNote = Pick<Note, "title" | "body">
export type Analysis = { words: number; sentences: number; top_terms: string[] }

export class ApiError extends Error {
  readonly status: number

  constructor(status: number) {
    super(`The API answered ${status}`)
    this.status = status
  }
}

/** Calls our own API. The browser adds the session cookie by itself. */
async function call<T>(path: string, method = "GET", body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    // The API refuses changes without this header. Other sites cannot add it, so they cannot act for the user.
    headers: { "X-Requested-With": "web", ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  })
  if (!response.ok) {
    throw new ApiError(response.status)
  }

  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  signOut: () => call<void>("/auth/logout", "POST"),
  createNote: (note: NewNote) => call<Note>("/api/notes", "POST", note),
  deleteNote: (id: string) => call<void>(`/api/notes/${id}`, "DELETE"),
}

export const sessionQuery = queryOptions({ queryKey: ["session"], queryFn: () => call<Session>("/auth/session"), staleTime: Infinity })
export const notesQuery = queryOptions({ queryKey: ["notes"], queryFn: () => call<Note[]>("/api/notes") })
export const noteQuery = (id: string) => queryOptions({ queryKey: ["notes", id], queryFn: () => call<Note>(`/api/notes/${id}`) })
export const analysisQuery = (id: string) =>
  queryOptions({
    queryKey: ["notes", id, "analysis"],
    queryFn: () => call<Analysis>(`/api/notes/${id}/analysis`),
    staleTime: Infinity,
    retry: false, // The API already retries the Python service. Retrying here too would multiply the calls.
  })

export function createQueryClient() {
  // The session ended while the page was open. Asking again moves the user to the sign-in screen.
  const onError = (error: Error) => {
    if (error instanceof ApiError && error.status === 401) {
      void client.invalidateQueries({ queryKey: sessionQuery.queryKey })
    }
  }
  const client = new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      queries: {
        // Try again when the server or the network failed, not when the request itself was wrong.
        retry: (count, error) => count < 2 && !(error instanceof ApiError && error.status < 500),
      },
    },
  })
  return client
}
