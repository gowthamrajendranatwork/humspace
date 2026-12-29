import { SoundButton } from "@/components/sound-button"
import type { Game, Player, Room, Turn } from "@/lib/api"
import { describe, nameOf, rounds, winner } from "@/lib/game-text"
import { teamIds, teams } from "@/lib/teams"
import { formatClock, useClock } from "@/lib/use-clock"
import { useTurnSounds } from "@/lib/use-sounds"
import { cn } from "@/lib/utils"

/** The big screen during and after a game. The server never sends it the movie of a running turn. */
export function TvGame({ room, game }: { room: Room; game: Game }) {
  return (
    <main className="grid min-h-dvh grid-rows-[auto_1fr_auto] gap-[2vmin] bg-stage p-[2vmin] text-white">
      <h1 className="sr-only">Dumb Charades</h1>
      <div className="grid grid-cols-2 gap-[2vmin]">
        {teamIds.map((team) => (
          <section key={team} className={cn("flex items-center justify-between rounded-[3vmin] px-[4vmin] py-[1.5vmin]", teams[team].className, team === "blue" && "flex-row-reverse")}>
            <h2 className="text-[max(1.5rem,7vmin)] leading-none font-extrabold">{teams[team].name}</h2>
            <p className="font-display text-[max(3rem,14vmin)] leading-none font-extrabold tabular-nums">{game[team]}</p>
          </section>
        ))}
      </div>

      <div className="grid place-content-center gap-[2vmin] text-center">
        {game.turn ? (
          <CurrentTurn key={game.turn.id} turn={game.turn} players={room.players} receivedAt={room.receivedAt} />
        ) : (
          <p className="font-display text-[max(3rem,18vmin)] leading-none font-extrabold text-marigold">{winner(game)}</p>
        )}
        {game.last && game.turn?.stage !== "acting" && (
          <p role="status" className="mx-auto max-w-[80vw] text-[max(1rem,3.6vmin)] text-balance text-white/85">
            {describe(game.last)}
          </p>
        )}
      </div>

      <footer className="flex flex-wrap justify-between gap-x-8 px-[2vmin] text-[max(0.875rem,2.8vmin)] text-white/80">
        <p>{game.ended ? "The host can start another game" : `${rounds[game.round]?.name}, turn ${game.turnInRound} of ${game.turnsPerTeam * 2}`}</p>
        <SoundButton />
        <p>
          Join late: {window.location.host}, code <strong className="font-display tracking-[0.1em] text-marigold">{room.code}</strong>
        </p>
      </footer>
    </main>
  )
}

function CurrentTurn({ turn, players, receivedAt }: { turn: Turn; players: Player[]; receivedAt: number }) {
  const clock = useClock(turn, receivedAt)
  useTurnSounds(turn.stage === "acting", clock.left)
  const actor = nameOf(players, turn.actorId)
  const team = teams[turn.team].name
  const started = turn.stage !== "ready" && turn.stage !== "shown"
  const text = {
    ready: actor ? `${actor} acts next for ${team}` : `${team}, who acts next?`,
    shown: `${actor} is looking at the movie`,
    acting: `${team}, what is ${actor} acting?`,
    paused: "Paused by the host",
    claimed: `${actor} says ${team} got it! It counts in ${clock.objectSeconds}`,
  }[turn.stage]

  return (
    <>
      {started && clock.left !== null && (
        <p
          className={cn(
            "font-display text-[max(5rem,34vmin)] leading-[0.85] font-extrabold tabular-nums",
            clock.left <= 10 && turn.stage === "acting" && "text-marigold",
          )}
        >
          {formatClock(clock.left)}
        </p>
      )}
      <p className={cn("font-display leading-tight font-bold text-balance", started && clock.left !== null ? "text-[max(1.5rem,7vmin)]" : "text-[max(2.5rem,12vmin)]")}>{text}</p>
      {started && turn.manyMovies && <p className="text-[max(1.5rem,6vmin)] font-bold text-marigold">{turn.guessed} guessed so far</p>}
      {clock.bonus && turn.stage === "acting" && <p className="text-[max(1rem,3.6vmin)] text-marigold">2 points in the first minute</p>}
    </>
  )
}
