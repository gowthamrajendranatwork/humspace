import type { Game } from "@/lib/api"
import { teamIds, teams } from "@/lib/teams"
import { cn } from "@/lib/utils"

export function Score({ game }: { game: Game }) {
  return (
    <dl className="grid grid-cols-2 gap-1 overflow-hidden rounded-2xl">
      {teamIds.map((team) => (
        <div key={team} className={cn("flex items-baseline justify-between px-4 py-2", teams[team].className)}>
          <dt className="font-medium">{teams[team].name}</dt>
          <dd className="font-display text-3xl leading-none font-extrabold tabular-nums">{game[team]}</dd>
        </div>
      ))}
    </dl>
  )
}
