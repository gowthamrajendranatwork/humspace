import { useEffect, useState } from "react"

import type { Turn } from "@/lib/api"

/**
 * Runs the clock on from what the server said when the room arrived. It is only for show: the server alone decides
 * when time is up.
 */
export function useClock(turn: Turn, receivedAt: number) {
  const [now, setNow] = useState(receivedAt)
  const ticks = turn.stage === "acting" || turn.stage === "claimed"
  useEffect(() => {
    if (!ticks) {
      return
    }
    const timer = setInterval(() => setNow(Date.now()), 200)
    return () => clearInterval(timer)
  }, [ticks])

  const since = Math.max(0, now - receivedAt)
  const usedMs = turn.usedMs + (turn.stage === "acting" ? since : 0)
  return {
    /** Whole seconds left. Null in a round without a timer. */
    left: turn.seconds === null ? null : Math.max(0, Math.ceil(turn.seconds - usedMs / 1000)),
    bonus: turn.seconds !== null && usedMs < turn.bonusSeconds * 1000,
    objectSeconds: turn.objectMs === null ? null : Math.max(0, Math.ceil((turn.objectMs - since) / 1000)),
  }
}

export const formatClock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`
