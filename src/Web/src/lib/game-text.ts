import type { Game, LastTurn, Player } from "@/lib/api"
import { teams } from "@/lib/teams"

export const rounds: Record<number, { name: string; rule: string }> = {
  1: { name: "Warm-up", rule: "No timer. One movie each, 1 point." },
  2: { name: "Beat the clock", rule: "Two minutes. 1 point, or 2 in the first minute." },
  3: { name: "Rapid fire", rule: "Two minutes, as many movies as you can. 1 point each, and two passes." },
}

export const nameOf = (players: Player[], id: string | null) => players.find((p) => p.id === id)?.name

/** What happened in the last turn, and who decided it, so that nobody can wonder. */
export function describe(last: LastTurn) {
  const who = last.actor ?? teams[last.team].name
  if (last.manyMovies) {
    const list = (guessed: boolean) => last.movies.filter((m) => m.guessed === guessed).map((m) => m.title)
    const missed = list(false)
    return `${teams[last.team].name} got ${last.points} ${last.points === 1 ? "movie" : "movies"}${last.points ? `: ${list(true).join(", ")}` : ""}.${missed.length ? ` Not guessed: ${missed.join(", ")}.` : ""}`
  }
  const movie = last.title ? ` The movie was ${last.title}.` : ""
  if (last.result === "guessed") {
    const by = { rivals: "", clock: "", host: " Marked correct by the host.", actor: ` ${who} said so, and nobody objected.` }[last.decidedBy ?? "rivals"]
    return `${teams[last.team].name} got it! ${last.points === 1 ? "1 point" : `${last.points} points`}.${by}${movie}`
  }
  if (last.result === "timeUp") {
    return `Time is up for ${who}.${movie}`
  }
  return last.decidedBy === "actor" ? `${who} gave up.${movie}` : `The host skipped a turn of ${teams[last.team].name}.${movie}`
}

/** The same for the TV, in as few words as possible. */
export function headline(last: LastTurn): { title: string; reason: string } {
  const team = teams[last.team].name
  const movie = last.title ?? ""
  if (last.manyMovies) {
    return { title: `${last.points} ${last.points === 1 ? "movie" : "movies"} for ${team}!`, reason: last.movies.map((m) => `${m.guessed ? "✓" : "✗"} ${m.title}`).join("   ") }
  }
  if (last.result === "guessed") {
    return { title: `${team} got it!`, reason: { rivals: "", clock: "", host: "The host says so", actor: "No objections" }[last.decidedBy ?? "rivals"] }
  }
  if (last.result === "timeUp") {
    return { title: "Time's up!", reason: movie }
  }
  return { title: last.decidedBy === "actor" ? "Next time!" : "Skipped", reason: movie }
}

export function winner(game: Game) {
  return game.red === game.blue ? "It's a draw!" : `${teams[game.red > game.blue ? "red" : "blue"].name} wins!`
}
