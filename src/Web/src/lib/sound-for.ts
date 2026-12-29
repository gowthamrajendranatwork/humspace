import type { Room } from "@/lib/api"
import type { Sound } from "@/lib/sounds"

/** What the big screen should play when a room changed from one state to the next. */
export function soundFor(before: Room, now: Room): Sound | null {
  const [was, is] = [before.game, now.game]
  if (is && is.id === was?.id) {
    if (is.ended) {
      return was.ended ? null : "winner"
    }
    // After an undo, the turn that had ended runs again. That is no new result.
    if (is.last && is.last.turnId !== was.last?.turnId && is.turn?.id !== was.last?.turnId) {
      const { result, points } = is.last
      return result === "guessed" ? (points === 2 && !is.last.manyMovies ? "bonus" : "correct") : result === "timeUp" ? "timeUp" : "missed"
    }
    if (is.turn && was.turn && is.turn.id === was.turn.id) {
      const [from, to] = [was.turn, is.turn]
      if (to.guessed > from.guessed) {
        return "point"
      }
      if (to.stage === "claimed" && from.stage !== "claimed") {
        return "claimed"
      }
      if (to.stage === "acting" && (from.stage === "ready" || from.stage === "shown")) {
        return "start"
      }
      if ((to.stage === "acting" && from.stage === "claimed") || to.passesLeft < from.passesLeft) {
        return "missed"
      }
    }
  }
  return now.players.some((p) => !before.players.some((b) => b.id === p.id)) ? "join" : null
}
