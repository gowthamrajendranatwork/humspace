import { useQuery } from "@tanstack/react-query"
import { QRCodeSVG } from "qrcode.react"
import { useEffect } from "react"
import { useParams } from "react-router"

import { RoomGone } from "@/components/room-gone"
import { Reconnecting, RoomLoading } from "@/components/room-loading"
import { hasStatus, roomQuery, type Player, type Team } from "@/lib/api"
import { teamIds, teams } from "@/lib/teams"
import { cn } from "@/lib/utils"

/** View only. It never shows a movie, because everyone can see it. */
export function Component() {
  const code = useParams().code!.toUpperCase()
  const query = useQuery(roomQuery(code))
  useScreenOn()

  if (!query.data) {
    return (
      <main className="p-6">
        <RoomLoading room={query} retryTo="/tv" />
      </main>
    )
  }
  if (hasStatus(query.error, 404)) {
    return (
      <main className="p-6">
        <RoomGone to="/tv" action="Type a new code" />
      </main>
    )
  }

  return (
    <main className="flex min-h-dvh flex-col gap-[2vmin] bg-stage p-[2vmin] text-white">
      <title>{`Room ${code} · Humspace`}</title>
      <Reconnecting room={query} />
      <header className="flex flex-wrap items-baseline justify-between gap-x-8 px-[2vmin]">
        <h1 className="text-[max(1.75rem,5vmin)] leading-tight font-extrabold">Scan your team's code</h1>
        <p className="text-[max(1rem,2.8vmin)] text-white/80">
          or open {window.location.host} and type{" "}
          <strong className="font-display text-[1.5em] leading-none font-extrabold tracking-[0.15em] text-marigold">{code}</strong>
        </p>
      </header>
      {/* One code at each edge of the screen, so that a camera sees only one of them. */}
      <div className="grid flex-1 gap-[2vmin] landscape:grid-cols-2">
        {teamIds.map((team) => (
          <TeamPanel key={team} team={team} code={code} players={query.data.players.filter((p) => p.team === team)} />
        ))}
      </div>
    </main>
  )
}

function TeamPanel({ team, code, players }: { team: Team; code: string; players: Player[] }) {
  return (
    <section className={cn("flex items-center gap-[3vmin] rounded-[3vmin] p-[3vmin]", teams[team].className, team === "blue" && "landscape:flex-row-reverse")}>
      <QRCodeSVG
        value={new URL(`/join/${code}/${team}`, window.location.origin).href}
        title={`Code to join the ${teams[team].name} team`}
        marginSize={3}
        className="h-auto w-[min(48vmin,55%)] shrink-0 rounded-[2vmin]"
      />
      <div className="min-w-0 flex-1 self-stretch">
        <h2 className="text-[max(2rem,8vmin)] leading-tight font-extrabold">{teams[team].name}</h2>
        {players.length === 0 ? (
          <p className="text-[max(1rem,3vmin)]">Waiting for the first player</p>
        ) : (
          // Smaller names when there are many, so that they all fit.
          <ul className={cn("font-display leading-tight font-medium", players.length > 8 ? "text-[max(0.875rem,2.9vmin)]" : "text-[max(1.125rem,4.4vmin)]")}>
            {players.map((player) => (
              <li key={player.id} className="break-words animate-in fade-in slide-in-from-bottom-2 duration-500">
                {player.name}
              </li>
            ))}
          </ul>
        )}
      </div>
    </section>
  )
}

/** Stops a laptop from going dark in the middle of the party. Not every browser can, and then nothing happens. */
function useScreenOn() {
  useEffect(() => {
    // The browser drops the lock when someone opens another tab, so ask again when they return.
    const keepOn = () => {
      if (document.visibilityState === "visible") {
        void navigator.wakeLock?.request("screen").catch(() => undefined)
      }
    }
    keepOn()
    document.addEventListener("visibilitychange", keepOn)
    return () => document.removeEventListener("visibilitychange", keepOn)
  }, [])
}
