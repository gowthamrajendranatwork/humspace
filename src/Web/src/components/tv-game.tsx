import { useEffect, useState } from "react"

import { SoundButton } from "@/components/sound-button"
import { Claim, Intro, Label, Name, NextActor, Result, Winner } from "@/components/tv-moments"
import { Backdrop } from "@/components/tv-stage"
import type { Game, Player, Room, Team, Turn } from "@/lib/api"
import { nameOf, rounds } from "@/lib/game-text"
import { teamIds, teams } from "@/lib/teams"
import { formatClock, useClock } from "@/lib/use-clock"
import { useNews } from "@/lib/use-news"
import { useTurnSounds } from "@/lib/use-sounds"
import { cn } from "@/lib/utils"

/** The big screen during and after a game. The server never sends it the movie of a running turn. */
export function TvGame({ room, game, isNew }: { room: Room; game: Game; isNew: boolean }) {
  const { turn } = game
  const calm = !turn || turn.stage === "ready" // As soon as the next actor goes on, so does the screen.
  const news = useNews(game.last?.turnId ?? null, 5000)
  const last = news && calm ? game.last : null
  const next = turn && turn.stage !== "ready" ? nameOf(room.players, game.nextActorId ?? null) : undefined

  return (
    <main className="relative isolate grid min-h-dvh grid-rows-[auto_1fr_auto] gap-[2vmin] overflow-hidden bg-stage p-[2vmin] text-white">
      <h1 className="sr-only">Dumb Charades</h1>
      <Backdrop dim={turn?.stage === "acting"} />
      <div className="grid grid-cols-2 gap-[2vmin]">
        {teamIds.map((team) => (
          <TeamScore key={team} team={team} points={game[team]} wait={last && !last.manyMovies && last.team === team ? 1900 : 0} />
        ))}
      </div>

      <div className="grid place-content-center text-center">
        {last ? (
          <Result key={last.turnId} last={last} />
        ) : !turn ? (
          <Winner game={game} />
        ) : isNew && calm ? (
          <Intro />
        ) : (
          <CurrentTurn key={turn.id} turn={turn} players={room.players} receivedAt={room.receivedAt} />
        )}
      </div>

      <footer className="flex flex-wrap items-center justify-between gap-x-8 px-[2vmin] text-[max(0.875rem,2.8vmin)] text-white/85">
        <p>{game.ended ? "" : `${rounds[game.round]?.name} · ${game.turnInRound} of ${game.turnsPerTeam * 2}`}</p>
        <SoundButton />
        {next && turn ? (
          <p>
            Next <strong className={cn("ml-[0.5em] rounded-full px-[0.8em] py-[0.2em]", teams[turn.team === "red" ? "blue" : "red"].className)}>{next}</strong>
          </p>
        ) : (
          <p>
            {window.location.host} <strong className="ml-[0.5em] font-display tracking-[0.1em] text-marigold">{room.code}</strong>
          </p>
        )}
      </footer>
    </main>
  )
}

/** Waits until the points from the middle of the screen have landed. */
function TeamScore({ team, points, wait }: { team: Team; points: number; wait: number }) {
  const [shown, setShown] = useState(points)
  useEffect(() => {
    const timer = setTimeout(() => setShown(points), wait)
    return () => clearTimeout(timer)
  }, [points, wait])
  return (
    <section className={cn("flex items-center justify-between rounded-[3vmin] px-[4vmin] py-[1.5vmin]", teams[team].className, team === "blue" && "flex-row-reverse")}>
      <h2 className="text-[max(1.5rem,7vmin)] leading-none font-extrabold">{teams[team].name}</h2>
      <p key={shown} className="animate-[bump_0.5s_ease-out] font-display text-[max(3rem,14vmin)] leading-none font-extrabold tabular-nums">
        {shown}
      </p>
    </section>
  )
}

function CurrentTurn({ turn, players, receivedAt }: { turn: Turn; players: Player[]; receivedAt: number }) {
  const clock = useClock(turn, receivedAt)
  useTurnSounds(turn.stage === "acting", clock.left)
  const actor = nameOf(players, turn.actorId)

  if (turn.stage === "ready" || turn.stage === "shown") {
    return <NextActor key={turn.actorId} team={turn.team} name={actor} looking={turn.stage === "shown"} />
  }
  if (turn.stage === "claimed") {
    return <Claim team={turn.team} ms={turn.objectMs ?? 0} />
  }
  return (
    <div className="space-y-[2vmin]">
      <Label>{turn.stage === "paused" ? "Paused" : clock.left === null ? "Acting now" : `What is ${actor} acting?`}</Label>
      {clock.left === null ? (
        <Name team={turn.team}>{actor}</Name>
      ) : (
        <p className={cn("font-display text-[max(5rem,38vmin)] leading-[0.85] font-extrabold tabular-nums", clock.left <= 10 && turn.stage === "acting" && "text-marigold")}>
          {formatClock(clock.left)}
        </p>
      )}
      {turn.manyMovies && (
        <p key={turn.guessed} className="animate-[bump_0.5s_ease-out] font-display text-[max(1.75rem,9vmin)] leading-none font-extrabold text-marigold">
          {turn.guessed} guessed
        </p>
      )}
      {clock.bonus && turn.stage === "acting" && <p className="mx-auto w-fit rounded-full bg-marigold px-[3vmin] py-[0.5vmin] text-[max(1.25rem,4.5vmin)] font-bold text-stage">2 points</p>}
    </div>
  )
}
