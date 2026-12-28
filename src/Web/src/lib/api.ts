import { QueryCache, QueryClient, MutationCache, queryOptions } from "@tanstack/react-query"

export type Session = { signedIn: boolean; name: string | null }
export type Account = { name: string; canHost: boolean; isOwner: boolean }
export type OpenRoom = { code: string; closesAt: string }
export type Team = "red" | "blue"
export type Player = { id: string; name: string; team: Team }
export type Join = Pick<Player, "name" | "team">
export type Room = { code: string; version: number; closesAt: string; players: Player[]; me: string | null; isHost: boolean }
export type Host = { id: string; name: string; email: string; kind: "guest" | "tester"; disabled: boolean }
export type Code = { id: string; label: string; uses: number; maxUses: number; expiresAt: string; works: boolean }
export type NewCode = { label: string; maxUses: number; daysValid: number }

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
  redeemCode: (code: string) => call<Account>("/api/account/code", "POST", { code }),
  openRoom: () => call<OpenRoom>("/api/rooms", "POST"),
  closeRoom: (code: string) => call<void>(`/api/rooms/${code}`, "DELETE"),
  join: (code: string, join: Join) => call<Room>(`/api/rooms/${code}/me`, "PUT", join),
  removePlayer: (code: string, id: string) => call<void>(`/api/rooms/${code}/players/${id}`, "DELETE"),
  changeHost: ({ id, kind, disabled }: Host) => call<Host>(`/api/owner/hosts/${id}`, "PUT", { kind, disabled }),
  createCode: (code: NewCode) => call<{ code: string; details: Code }>("/api/owner/codes", "POST", code),
  endCode: (id: string) => call<void>(`/api/owner/codes/${id}`, "DELETE"),
}

export const sessionQuery = queryOptions({ queryKey: ["session"], queryFn: () => call<Session>("/auth/session"), staleTime: Infinity })
export const accountQuery = queryOptions({ queryKey: ["account"], queryFn: () => call<Account>("/api/account") })
export const openRoomsQuery = queryOptions({ queryKey: ["rooms"], queryFn: () => call<OpenRoom[]>("/api/rooms") })
export const hostsQuery = queryOptions({ queryKey: ["owner", "hosts"], queryFn: () => call<Host[]>("/api/owner/hosts") })
export const codesQuery = queryOptions({ queryKey: ["owner", "codes"], queryFn: () => call<Code[]>("/api/owner/codes") })

export const hasStatus = (error: unknown, status: number) => error instanceof ApiError && error.status === status

/** Asks every second: "anything newer than version 41?" Usually the answer is an empty "no". */
export const roomQuery = (code: string) =>
  queryOptions({
    queryKey: ["room", code],
    queryFn: async ({ client, queryKey }) => {
      const held = () => client.getQueryData<Room>(queryKey)
      const since = held()?.version
      const room = await call<Room | undefined>(`/api/rooms/${code}${since === undefined ? "" : `?since=${since}`}`)
      // Joining also returns the room. An answer that was already on its way then must not undo it.
      const newest = held()
      return newest && (!room || room.version < newest.version) ? newest : room!
    },
    refetchInterval: (query) => (hasStatus(query.state.error, 404) ? false : 1000),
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
