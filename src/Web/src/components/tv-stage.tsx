import { Clapperboard, Film, Popcorn, Star, Ticket, Video } from "lucide-react"
import type { CSSProperties } from "react"

import { cn } from "@/lib/utils"

const props = [
  { Icon: Clapperboard, place: "left-[3%] top-[34%]" },
  { Icon: Popcorn, place: "right-[4%] top-[36%]" },
  { Icon: Star, place: "left-[8%] top-[58%]" },
  { Icon: Film, place: "right-[8%] top-[60%]" },
  { Icon: Ticket, place: "left-[3%] top-[78%]" },
  { Icon: Video, place: "right-[3%] top-[80%]" },
]

/**
 * Two slow spotlights, and things from the movies at the edges. The middle stays calm, and everything gets darker
 * while someone acts. Only position and opacity move, because the computer in a TV is slow.
 */
export function Backdrop({ dim = false }: { dim?: boolean }) {
  return (
    <div aria-hidden="true" className={cn("pointer-events-none absolute inset-0 -z-10 overflow-hidden transition-opacity duration-1000", dim ? "opacity-35" : "opacity-100")}>
      <div className="spotlight left-[8%]" />
      <div className="spotlight right-[8%] [animation-delay:-7s]" />
      {props.map(({ Icon, place }, i) => (
        <Icon key={place} strokeWidth={1.25} className={cn("absolute size-[11vmin] animate-[drift_12s_ease-in-out_infinite_alternate] text-marigold/25", place)} style={{ animationDelay: `${i * -3}s` }} />
      ))}
    </div>
  )
}

const colors = ["bg-marigold", "bg-white", "bg-team-red", "bg-team-blue"]

/** Falls once. Each piece gets its place from its number, so that drawing the screen again does not move it. */
export function Confetti() {
  return (
    <div aria-hidden="true" className="pointer-events-none fixed inset-0 z-20 overflow-hidden">
      {Array.from({ length: 70 }, (_, i) => (
        <span
          key={i}
          className={cn("absolute -top-[6vmin] h-[3vmin] w-[1.6vmin] rounded-[0.3vmin] opacity-0", colors[i % colors.length])}
          style={
            {
              left: `${(i * 61.8) % 100}%`,
              "--sway": `${((i * 37) % 30) - 15}vmin`,
              animation: `confetti ${2.6 + ((i * 7) % 10) / 6}s ${((i * 29) % 70) / 35}s ease-in both`,
            } as CSSProperties
          }
        />
      ))}
    </div>
  )
}
