import { GiveTurn } from "@/components/give-turn"
import { Button } from "@/components/ui/button"
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from "@/components/ui/dialog"
import { api, type Game, type GameSettings, type Move, type Room, type SendMove, type Turn } from "@/lib/api"
import { useRoomChange } from "@/lib/use-room-change"

/** The host can always move the game on. The big screen says so, because the host is also playing. */
export function HostControls({ room, game, turn, act }: { room: Room; game: Game; turn: Turn; act: (move: Move, playerId?: string) => void }) {
  const change = useRoomChange(room.code, (settings: GameSettings) => api.changeGame(room.code, settings))
  const send = useRoomChange(room.code, (input: SendMove) => api.move(room.code, input))
  const end = useRoomChange(room.code, () => api.endGame(room.code))
  // In rapid fire, only the point goes: the clock has moved on, so there is nothing to play again.
  const wrong = turn.lastGuessedId
    ? { turnId: turn.id, movieId: turn.lastGuessedId }
    : game.last?.canUndo
      ? { turnId: game.last.turnId, movieId: game.last.manyMovies ? game.last.movies.findLast((m) => m.guessed)?.id : undefined }
      : null
  const others = room.players.filter((p) => p.team === turn.team && p.id !== turn.actorId)
  const started = turn.stage === "acting" || turn.stage === "paused" || turn.stage === "claimed"

  return (
    <details className="rounded-3xl border bg-card">
      <summary className="cursor-pointer rounded-3xl px-6 py-4 font-display text-lg font-semibold outline-none focus-visible:ring-3 focus-visible:ring-ring">
        Host controls
      </summary>
      <div className="grid grid-cols-2 gap-2 px-6 pb-6">
        {started && <Button onClick={() => act("gotIt")}>Mark correct</Button>}
        {turn.stage === "acting" && (
          <Button variant="outline" onClick={() => act("pause")}>
            Pause
          </Button>
        )}
        {turn.stage === "paused" && (
          <Button variant="outline" onClick={() => act("resume")}>
            Resume
          </Button>
        )}
        <Button variant="outline" onClick={() => send.mutate({ move: "skip", turnId: turn.id })}>
          Skip this turn
        </Button>
        {others.length > 0 && <GiveTurn act={act} players={others} label="Change the actor" />}
        {wrong && (
          <Button variant="outline" onClick={() => send.mutate({ move: "undo", ...wrong })}>
            {wrong.movieId ? "Take back last point" : "Undo last result"}
          </Button>
        )}
        <Button variant="outline" onClick={() => change.mutate({ timersOff: !game.timersOff, turnsPerTeam: game.turnsPerTeam })}>
          Turn timers {game.timersOff ? "on" : "off"}
        </Button>
        {game.turnsPerTeam > 1 && (
          <Button variant="outline" onClick={() => change.mutate({ timersOff: game.timersOff, turnsPerTeam: game.turnsPerTeam - 1 })}>
            One turn less
          </Button>
        )}
        <Dialog>
          <DialogTrigger render={<Button variant="destructive" />}>End the game</DialogTrigger>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>End this game?</DialogTitle>
              <DialogDescription>The score stays as it is now. The room stays open, so you can play again.</DialogDescription>
            </DialogHeader>
            <DialogFooter>
              <DialogClose render={<Button variant="outline" />}>Keep playing</DialogClose>
              <Button onClick={() => end.mutate(undefined)} disabled={end.isPending}>
                End now
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
        <p className="col-span-2 text-sm text-muted-foreground">
          {game.timersOff ? "Timers are off." : "Timers are on."} Each team has {game.turnsPerTeam} {game.turnsPerTeam === 1 ? "turn" : "turns"} in this round. A
          timer change starts with the next turn.
        </p>
      </div>
    </details>
  )
}
