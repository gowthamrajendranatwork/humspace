import { QueryCache, QueryClient, MutationCache, queryOptions } from "@tanstack/react-query"

export type Session = { signedIn: boolean; name: string | null }
export type Account = { name: string; canHost: boolean; isOwner: boolean }
export type OpenRoom = { code: string; closesAt: string }
export type Language = "tamil" | "english"
export type Team = "red" | "blue"
export type Player = { id: string; name: string; team: Team; onBreak: boolean }
export type Join = Pick<Player, "name" | "team">
export type Stage = "ready" | "shown" | "acting" | "paused" | "claimed"
export type Turn = {
  id: string
  team: Team
  actorId: string | null
  stage: Stage
  /** The time limit. Null in a round without a timer. */
  seconds: number | null
  bonusSeconds: number
  usedMs: number
  /** While the actor's "They got it!" waits: how long the rivals can still object. */
  objectMs: number | null
  movieId: string | null
  /** Only for a phone that may see it. */
  title: string | null
  /** The same title in English letters. A movie that someone typed has none. */
  letters: string | null
  canSwap: boolean
  /** Rapid fire: the actor gets one movie after another. */
  manyMovies: boolean
  passesLeft: number
  /** Movies guessed so far in this turn. */
  guessed: number
  lastGuessedId: string | null
}
export type LastTurn = {
  turnId: string
  team: Team
  actor: string | null
  result: "guessed" | "timeUp" | "skipped" | null
  decidedBy: "rivals" | "actor" | "host" | "clock" | null
  points: number
  title: string | null
  canUndo: boolean
  manyMovies: boolean
  /** Only for a turn with many movies. */
  movies: { id: string; title: string; guessed: boolean }[]
}
/** A movie that your team keeps for the other team. */
export type Queued = { id: string; title: string; mine: boolean }
export type Movie = { id: string; title: string; letters: string; year: number }
export type Game = {
  id: string
  ended: boolean
  rounds: number[]
  round: number
  turnsPerTeam: number
  turnInRound: number
  timersOff: boolean
  red: number
  blue: number
  turn: Turn | null
  last: LastTurn | null
  /** Who acts for the other team after this turn. The version before does not send it. */
  nextActorId?: string | null
}
export type RoomView = {
  code: string
  version: number
  closesAt: string
  players: Player[]
  me: string | null
  isHost: boolean
  /** Only for the host. Null means no limit. */
  gamesLeft: number | null
  game: Game | null
  /** Your own movies, and during a game your whole team's. */
  queue: Queued[]
  language: Language
}
/** With the moment it arrived on this device, so a clock can run on from there. A phone whose own clock is wrong still counts right. */
export type Room = RoomView & { receivedAt: number }
export type Move = "show" | "swap" | "start" | "gotIt" | "theyGotIt" | "notYet" | "skip" | "giveTo" | "pause" | "resume" | "undo"
export type SendMove = { move: Move; turnId: string; movieId?: string | null; playerId?: string }
export type NewGame = { rounds: number[]; timersOff: boolean }
export type GameSettings = { timersOff: boolean; turnsPerTeam: number }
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

async function callRoom(path: string, method?: string, body?: unknown): Promise<Room | undefined> {
  const room = await call<RoomView | undefined>(path, method, body)
  // While a release rolls out, the version before may answer this page. It knows no languages yet.
  return room && { ...room, language: room.language ?? "tamil", receivedAt: Date.now() }
}

/** For the calls that always return the room. Only asking for news can return nothing. */
const changeRoom = async (path: string, method: string, body?: unknown) => (await callRoom(path, method, body))!

export const api = {
  signOut: () => call<void>("/auth/logout", "POST"),
  redeemCode: (code: string) => call<Account>("/api/account/code", "POST", { code }),
  openRoom: () => call<OpenRoom>("/api/rooms", "POST"),
  closeRoom: (code: string) => call<void>(`/api/rooms/${code}`, "DELETE"),
  join: (code: string, join: Join) => changeRoom(`/api/rooms/${code}/me`, "PUT", join),
  removePlayer: (code: string, id: string) => call<void>(`/api/rooms/${code}/players/${id}`, "DELETE"),
  setBreak: (code: string, id: string, onBreak: boolean) => call<void>(`/api/rooms/${code}/players/${id}/break`, "PUT", { onBreak }),
  chooseLanguage: (code: string, language: Language) => changeRoom(`/api/rooms/${code}/language`, "PUT", { language }),
  startGame: (code: string, game: NewGame) => changeRoom(`/api/rooms/${code}/game`, "POST", game),
  changeGame: (code: string, settings: GameSettings) => changeRoom(`/api/rooms/${code}/game`, "PUT", settings),
  endGame: (code: string) => changeRoom(`/api/rooms/${code}/game`, "DELETE"),
  move: (code: string, { turnId, ...move }: SendMove) => changeRoom(`/api/rooms/${code}/game/turns/${turnId}`, "POST", move),
  queueMovie: (code: string, movie: { movieId: string } | { title: string }) => changeRoom(`/api/rooms/${code}/queue`, "POST", movie),
  unqueueMovie: (code: string, id: string) => changeRoom(`/api/rooms/${code}/queue/${id}`, "DELETE"),
  changeHost: ({ id, kind, disabled }: Host) => call<Host>(`/api/owner/hosts/${id}`, "PUT", { kind, disabled }),
  createCode: (code: NewCode) => call<{ code: string; details: Code }>("/api/owner/codes", "POST", code),
  endCode: (id: string) => call<void>(`/api/owner/codes/${id}`, "DELETE"),
}

export const sessionQuery = queryOptions({ queryKey: ["session"], queryFn: () => call<Session>("/auth/session"), staleTime: Infinity })
export const accountQuery = queryOptions({ queryKey: ["account"], queryFn: () => call<Account>("/api/account") })
export const moviesQuery = (language: Language) =>
  queryOptions({ queryKey: ["movies", language], queryFn: () => call<Movie[]>(`/api/movies?language=${language}`), staleTime: Infinity })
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
      const room = await callRoom(`/api/rooms/${code}${since === undefined ? "" : `?since=${since}`}`)
      return newest(held(), room)!
    },
    refetchInterval: (query) => (hasStatus(query.state.error, 404) ? false : 1000),
  })

/** Every change also returns the room, so answers can arrive in the wrong order. An older one must not undo a newer one. */
export const newest = (held: Room | undefined, arrived: Room | undefined) =>
  held && (!arrived || arrived.version < held.version) ? held : arrived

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
