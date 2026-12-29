import { useEffect, useState, type CSSProperties, type ReactNode } from "react"

import { Confetti } from "@/components/tv-stage"
import type { Game, LastTurn, Team } from "@/lib/api"
import { describe, headline, winner } from "@/lib/game-text"
import { speaker } from "@/lib/speaker"
import { teams } from "@/lib/teams"
import { cn } from "@/lib/utils"

export const Label = ({ children }: { children: ReactNode }) => <p className="text-[max(1.25rem,5vmin)] leading-tight font-semibold text-white/85">{children}</p>

export const Name = ({ team, children }: { team: Team; children: ReactNode }) => (
  <p className={cn("mx-auto max-w-[80vw] rounded-[4vmin] px-[6vmin] py-[2vmin] font-display text-[max(3rem,21vmin)] leading-[1.05] font-extrabold break-words", teams[team].className)}>{children}</p>
)

/** Before the first turn of a game. */
export function Intro() {
  return (
    <div className="space-y-[1vmin] font-display text-[max(3rem,18vmin)] leading-none font-extrabold">
      {["Lights", "Camera", "Action!"].map((word, i) => (
        <p key={word} className={cn("animate-[pop_0.5s_ease-out_both]", i === 2 && "text-marigold")} style={{ animationDelay: `${i * 0.9}s` }}>
          {word}
        </p>
      ))}
    </div>
  )
}

export function NextActor({ team, name, looking }: { team: Team; name?: string; looking: boolean }) {
  // Everyone was looking at the last result, so say that it goes on.
  useEffect(() => speaker.play("next"), [])
  return (
    <div className="animate-[pop_0.5s_ease-out_both] space-y-[2vmin]">
      <Label>{looking ? "Looking at the movie" : name ? "Next actor" : "Who acts next?"}</Label>
      <Name team={team}>{name ?? teams[team].name}</Name>
    </div>
  )
}

/** The actor says "They got it!". The ring closes, and the drums grow, for as long as the other team can object. */
export function Claim({ team, ms }: { team: Team; ms: number }) {
  const [wait] = useState(ms) // A later answer from the server must not start the ring again.
  useEffect(() => speaker.startRoll(wait / 1000), [wait])
  return (
    <div className="grid place-items-center">
      <svg aria-hidden="true" viewBox="0 0 100 100" className="col-start-1 row-start-1 size-[56vmin] -rotate-90">
        <circle cx="50" cy="50" r="46" fill="none" stroke="currentColor" strokeWidth="3" className="text-white/20" />
        <circle
          cx="50"
          cy="50"
          r="46"
          fill="none"
          stroke="currentColor"
          strokeWidth="6"
          strokeLinecap="round"
          pathLength="100"
          strokeDasharray="100"
          className="text-marigold"
          style={{ animation: `ring ${wait}ms linear both` }}
        />
      </svg>
      <div className="col-start-1 row-start-1 animate-[heartbeat_0.8s_ease-in-out_infinite] space-y-[1vmin]">
        <p className="font-display text-[max(2rem,10vmin)] leading-none font-extrabold">Got it?</p>
        <p className={cn("mx-auto w-fit rounded-full px-[3vmin] text-[max(1.25rem,4.5vmin)] font-bold", teams[team].className)}>{teams[team].name}</p>
      </div>
    </div>
  )
}

export function Result({ last }: { last: LastTurn }) {
  const { title, reason } = headline(last)
  return (
    <div className="space-y-[2vmin]">
      {last.points > 0 && (
        <>
          <Confetti />
          {/* Two of them: one stays, and one flies into the score. */}
          <div aria-hidden="true" className="grid font-display text-[max(6rem,40vmin)] leading-[0.8] font-extrabold text-marigold">
            <p className="col-start-1 row-start-1 animate-[pop_0.4s_ease-out_both]">+{last.points}</p>
            <p className="z-10 col-start-1 row-start-1" style={{ "--to": last.team === "red" ? "-6vw" : "6vw", animation: "fly 0.9s 1.1s ease-in both" } as CSSProperties}>
              +{last.points}
            </p>
          </div>
        </>
      )}
      <p aria-hidden="true" className={cn("font-display leading-none font-extrabold", last.points > 0 ? "text-[max(2rem,9vmin)]" : "text-[max(3rem,18vmin)]")}>
        {title}
      </p>
      {reason && (
        <p aria-hidden="true" className={cn("mx-auto max-w-[80vw] text-balance", last.title ? "font-display text-[max(1.75rem,10vmin)] leading-tight font-bold text-marigold" : "text-[max(1.25rem,5vmin)] text-white/85")}>
          {reason}
        </p>
      )}
      <p role="status" className="sr-only">
        {describe(last)}
      </p>
    </div>
  )
}

export function Winner({ game }: { game: Game }) {
  useEffect(() => {
    speaker.play("winner")
    // When the cheering is over, a tune that asks for more.
    const again = [9_000, 30_000].map((ms) => setTimeout(() => speaker.play("oneMore"), ms))
    return () => again.forEach(clearTimeout)
  }, [])
  return (
    <div className="space-y-[4vmin]">
      <Confetti />
      <p className="animate-[pop_0.6s_ease-out_both] font-display text-[max(3rem,24vmin)] leading-none font-extrabold text-marigold">{winner(game)}</p>
      <p className="animate-[heartbeat_1.6s_ease-in-out_infinite] font-display text-[max(1.75rem,8vmin)] leading-none font-bold">One more game?</p>
    </div>
  )
}
