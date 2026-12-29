import { useId, useState } from "react"

import { Button } from "@/components/ui/button"
import { api, hasStatus, type Language, type NewGame, type Room } from "@/lib/api"
import { rounds } from "@/lib/game-text"
import { languageIds, languages } from "@/lib/languages"
import { teamIds, teams } from "@/lib/teams"
import { useRoomChange } from "@/lib/use-room-change"

export function StartGame({ room }: { room: Room }) {
  const [chosen, setChosen] = useState(room.game?.rounds ?? [1, 2, 3])
  const [timersOff, setTimersOff] = useState(room.game?.timersOff ?? false)
  const start = useRoomChange(room.code, (game: NewGame) => api.startGame(room.code, game))
  const choose = useRoomChange(room.code, (language: Language) => api.chooseLanguage(room.code, language))
  const language = choose.isPending ? choose.variables : room.language // Seen at once, without waiting for the server.
  const empty = teamIds.find((team) => !room.players.some((p) => p.team === team))
  const why =
    room.gamesLeft === 0
      ? "You have no games left today. More come back over the next 24 hours."
      : empty
        ? `The ${teams[empty].name} team needs a player first.`
        : chosen.length === 0
          ? "Choose at least one round."
          : null

  return (
    <section className="space-y-4 rounded-3xl bg-stage p-6 text-white">
      <h2 className="text-2xl font-bold">{room.game ? "Play again" : "Start the game"}</h2>
      <fieldset>
        <legend className="mb-2 font-medium">Movies in</legend>
        <div className="grid grid-cols-2 gap-2">
          {languageIds.map((id) => (
            <label
              key={id}
              className="relative flex min-h-12 items-center justify-center rounded-2xl border-2 border-white/30 font-semibold has-checked:border-marigold has-checked:bg-marigold has-checked:text-stage has-focus-visible:ring-3 has-focus-visible:ring-white"
            >
              <input type="radio" name="language" className="absolute inset-0 cursor-pointer opacity-0" checked={language === id} onChange={() => choose.mutate(id)} />
              {languages[id].name}
            </label>
          ))}
        </div>
      </fieldset>
      <fieldset className="space-y-1">
        <legend className="sr-only">Rounds</legend>
        {Object.entries(rounds).map(([key, round]) => {
          const number = Number(key)
          return (
            <Check
              key={key}
              checked={chosen.includes(number)}
              onChange={(on) => setChosen(on ? [...chosen, number].toSorted() : chosen.filter((n) => n !== number))}
              title={round.name}
              text={round.rule}
            />
          )
        })}
        <Check checked={timersOff} onChange={setTimersOff} title="Play without timers" text="You can change this between turns." />
      </fieldset>
      {start.isError && (
        <p role="alert">
          {hasStatus(start.error, 503) ? "Too many games are running right now. Try again in a few minutes." : "The game did not start. Please try again."}
        </p>
      )}
      <Button
        size="lg"
        className="w-full bg-marigold text-stage hover:bg-marigold/85"
        disabled={why !== null || start.isPending}
        onClick={() => start.mutate({ rounds: chosen, timersOff })}
      >
        {room.game ? "Play again" : "Start the game"}
      </Button>
      {(why || room.gamesLeft !== null) && (
        <p className="text-sm text-white/80">{why ?? `${room.gamesLeft} ${room.gamesLeft === 1 ? "game" : "games"} left today`}</p>
      )}
    </section>
  )
}

type CheckProps = { checked: boolean; onChange: (on: boolean) => void; title: string; text: string }

function Check({ checked, onChange, title, text }: CheckProps) {
  const id = useId()
  return (
    <div className="flex min-h-12 items-start gap-3 py-2">
      <input id={id} type="checkbox" checked={checked} onChange={(e) => onChange(e.target.checked)} className="shrink-0 mt-0.5 size-5 accent-marigold" />
      <label htmlFor={id} className="cursor-pointer">
        <span className="block font-medium">{title}</span>
        <span className="block text-sm text-white/80">{text}</span>
      </label>
    </div>
  )
}
