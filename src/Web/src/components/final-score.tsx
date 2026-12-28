import { Score } from "@/components/score"
import type { Game } from "@/lib/api"
import { winner } from "@/lib/game-text"

export function FinalScore({ game }: { game: Game }) {
  return (
    <section className="space-y-3">
      <h2 className="text-4xl font-extrabold">{winner(game)}</h2>
      <Score game={game} />
    </section>
  )
}
