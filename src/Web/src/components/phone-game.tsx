import { useEffect, useState, type ReactNode } from "react"

import { GiveTurn } from "@/components/give-turn"
import { HostControls } from "@/components/host-controls"
import { Score } from "@/components/score"
import { Button } from "@/components/ui/button"
import { api, type Game, type Move, type Player, type Room, type SendMove, type Turn } from "@/lib/api"
import { describe, nameOf, rounds } from "@/lib/game-text"
import { languages } from "@/lib/languages"
import { teams } from "@/lib/teams"
import { formatClock, useClock } from "@/lib/use-clock"
import { useRoomChange } from "@/lib/use-room-change"
import { useScreenOn } from "@/lib/use-screen-on"
import { cn } from "@/lib/utils"

type Do = (move: Move, playerId?: string) => void
type RoleProps = { turn: Turn; actor: string; act: Do; busy: boolean; objectSeconds: number | null; lang: string }

/** What one player sees during a game. The server sends the movie only to the actor and the referees. */
export function PhoneGame({ room, game, me }: { room: Room; game: Game; me?: Player }) {
  useScreenOn()
  const move = useRoomChange(room.code, (input: SendMove) => api.move(room.code, input))
  const { turn } = game
  if (!turn) {
    return null
  }
  const act: Do = (name, playerId) => move.mutate({ move: name, turnId: turn.id, movieId: turn.movieId, playerId })

  return (
    <div className="space-y-5">
      <Score game={game} />
      <p className="text-sm text-muted-foreground">
        {rounds[game.round]?.name}, turn {game.turnInRound} of {game.turnsPerTeam * 2}
      </p>
      {me && me.id === game.nextActorId && <p className={cn("rounded-2xl px-4 py-3 font-display text-xl font-bold", teams[me.team].className)}>You're next!</p>}
      {turn.stage === "ready" && game.last && <p role="status">{describe(game.last)}</p>}
      <CurrentTurn key={turn.id} room={room} turn={turn} me={me} act={act} busy={move.isPending} />
      {room.isHost && <HostControls room={room} game={game} turn={turn} act={act} />}
    </div>
  )
}

function CurrentTurn({ room, turn, me, act, busy }: { room: Room; turn: Turn; me?: Player; act: Do; busy: boolean }) {
  const clock = useClock(turn, room.receivedAt)
  const actor = nameOf(room.players, turn.actorId) ?? "Nobody"
  const role = { turn, actor, act, busy, objectSeconds: clock.objectSeconds, lang: languages[room.language].tag }

  return (
    <section className={cn("space-y-5 rounded-3xl p-6", teams[turn.team].className)}>
      {turn.stage !== "ready" && turn.stage !== "shown" && clock.left !== null && (
        <p className="flex items-baseline justify-between">
          <span className="font-display text-5xl leading-none font-extrabold tabular-nums">{formatClock(clock.left)}</span>
          {clock.bonus && <span>2 points right now</span>}
          {turn.manyMovies && <span>{turn.guessed} guessed so far</span>}
        </p>
      )}
      {me?.id === turn.actorId && me ? (
        <Actor {...role} teammates={room.players.filter((p) => p.team === turn.team && p.id !== me.id)} />
      ) : me?.team === turn.team ? (
        <Guesser {...role} me={me} teammates={room.players.filter((p) => p.team === turn.team && p.id !== turn.actorId)} />
      ) : me ? (
        <Referee {...role} />
      ) : (
        <Heading>{turn.stage === "ready" || turn.stage === "shown" ? `${actor} acts next` : `${actor} is acting`}</Heading>
      )}
    </section>
  )
}

function Actor({ turn, lang, act, busy, objectSeconds, teammates }: RoleProps & { teammates: Player[] }) {
  switch (turn.stage) {
    case "ready":
      return (
        <>
          <Heading>It's your turn to act</Heading>
          <p>Hide your phone from your team, then look at your movie.</p>
          <Big onClick={() => act("show")} disabled={busy}>
            Show my movie
          </Big>
          {teammates.length > 0 && <GiveTurn className={cn("h-11 w-full", quiet)} act={act} players={teammates} label="Let someone else act" />}
        </>
      )
    case "shown":
      return (
        <>
          <Movie turn={turn} lang={lang} />
          <p>Take your time. The clock starts when you tap Start.</p>
          <Big onClick={() => act("start")} disabled={busy}>
            Start
          </Big>
          {turn.canSwap && (
            <Small onClick={() => act("swap")} disabled={busy}>
              I don't know it, give me another
            </Small>
          )}
        </>
      )
    case "claimed":
      return (
        <>
          <Movie turn={turn} lang={lang} />
          <p role="status">The other team can object for {objectSeconds} more seconds.</p>
        </>
      )
    case "paused":
      return (
        <>
          <Movie turn={turn} lang={lang} />
          <Paused />
        </>
      )
    default:
      return (
        <>
          <Movie turn={turn} lang={lang} />
          <JustDealt key={turn.movieId} turn={turn}>
            {(tooSoon) => (
              <>
                <Big onClick={() => act("theyGotIt")} disabled={busy || tooSoon}>
                  They got it!
                </Big>
                {turn.manyMovies ? (
                  <Small onClick={() => act("skip")} disabled={busy || tooSoon || turn.passesLeft === 0}>
                    Next movie, please ({turn.passesLeft} {turn.passesLeft === 1 ? "pass" : "passes"} left)
                  </Small>
                ) : (
                  <Small onClick={() => act("skip")} disabled={busy}>
                    Give up
                  </Small>
                )}
              </>
            )}
          </JustDealt>
        </>
      )
  }
}

function Guesser({ turn, actor, act, objectSeconds, me, teammates }: RoleProps & { me: Player; teammates: Player[] }) {
  switch (turn.stage) {
    case "ready":
      return (
        <>
          <Heading>{turn.actorId ? `${actor} acts next` : "Who acts next?"}</Heading>
          <p>You guess. Say the movie out loud.</p>
          <Small onClick={() => act("giveTo", me.id)}>I'll act instead</Small>
          {teammates.length > 1 && <GiveTurn className={cn("h-11 w-full", quiet)} act={act} players={teammates.filter((p) => p.id !== me.id)} label="Choose someone else" />}
        </>
      )
    case "shown":
      return <Heading>{actor} is looking at the movie</Heading>
    case "claimed":
      return (
        <>
          <Heading>{actor} says you got it!</Heading>
          <p role="status">It counts in {objectSeconds} seconds, unless the other team objects.</p>
        </>
      )
    case "paused":
      return <Paused />
    default:
      return (
        <>
          <Heading>What is {actor} acting?</Heading>
          <p>Say every idea out loud.</p>
        </>
      )
  }
}

function Referee({ turn, lang, actor, act, busy, objectSeconds }: RoleProps) {
  switch (turn.stage) {
    case "ready":
    case "shown":
      return (
        <>
          <Heading>{turn.actorId ? `${actor} gets ready` : `${teams[turn.team].name} chooses who acts`}</Heading>
          <p>You are the referees. You see the movie when the acting starts.</p>
        </>
      )
    case "claimed":
      return (
        <>
          <Movie turn={turn} lang={lang} />
          <p role="status">
            {actor} says they got it. It counts in {objectSeconds} seconds.
          </p>
          <Big onClick={() => act("gotIt")} disabled={busy}>
            Yes, they got it
          </Big>
          <Small onClick={() => act("notYet")} disabled={busy}>
            Not yet
          </Small>
        </>
      )
    default:
      return (
        <>
          <Movie turn={turn} lang={lang} />
          {turn.stage === "paused" && <Paused />}
          <p>Don't say it. Tap when you hear {teams[turn.team].name} say it.</p>
          <JustDealt key={turn.movieId} turn={turn}>
            {(tooSoon) => (
              <Big onClick={() => act("gotIt")} disabled={busy || tooSoon}>
                Got it
              </Big>
            )}
          </JustDealt>
        </>
      )
  }
}

/**
 * In rapid fire a new movie takes the place of the last one. A second tap, or another referee's tap for the last movie,
 * would land on the new one, so its buttons wait a moment.
 */
function JustDealt({ turn, children }: { turn: Turn; children: (tooSoon: boolean) => ReactNode }) {
  const [tooSoon, setTooSoon] = useState(turn.manyMovies)
  useEffect(() => {
    const timer = setTimeout(() => setTooSoon(false), 1500)
    return () => clearTimeout(timer)
  }, [])
  return children(tooSoon)
}

const quiet = "border-white/60 bg-transparent text-white hover:bg-white/15 hover:text-white dark:border-white/60 dark:bg-transparent dark:hover:bg-white/15"

type ActionProps = { onClick: () => void; disabled?: boolean; children: ReactNode }

const Big = (props: ActionProps) => <Button {...props} className="h-24 w-full rounded-2xl bg-white font-display text-3xl font-extrabold text-stage hover:bg-white/90" />
const Small = (props: ActionProps) => <Button {...props} size="lg" variant="outline" className={cn("w-full", quiet)} />
const Heading = ({ children }: { children: ReactNode }) => <h2 className="text-3xl leading-tight font-extrabold break-words">{children}</h2>
const Paused = () => <Heading>The host paused the game</Heading>

const lettersKey = "english-letters"

/** In its own script, with English letters below: many people speak a language without reading it. This phone remembers who hides them. */
function Movie({ turn, lang }: { turn: Turn; lang: string }) {
  const [letters, setLetters] = useState(() => localStorage.getItem(lettersKey) !== "off")
  const toggle = () => {
    localStorage.setItem(lettersKey, letters ? "off" : "on")
    setLetters(!letters)
  }
  return (
    <div className="space-y-2">
      <h2 lang={lang} className="text-5xl leading-tight font-extrabold break-words">
        {turn.title}
      </h2>
      {turn.letters && letters && <p className="text-2xl font-semibold break-words">{turn.letters}</p>}
      {turn.letters && (
        <button type="button" onClick={toggle} className="min-h-11 rounded-lg underline underline-offset-4 outline-none focus-visible:ring-3 focus-visible:ring-white">
          {letters ? "Hide English letters" : "Show in English letters"}
        </button>
      )}
    </div>
  )
}
