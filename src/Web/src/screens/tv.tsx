import { useQuery } from "@tanstack/react-query"
import { QRCodeSVG } from "qrcode.react"
import { useParams } from "react-router"

import { SoundButton } from "@/components/sound-button"
import { TvGame } from "@/components/tv-game"
import { Backdrop } from "@/components/tv-stage"
import { RoomGone } from "@/components/room-gone"
import { Reconnecting, RoomLoading } from "@/components/room-loading"
import { hasStatus, roomQuery, type Player, type Room, type Team } from "@/lib/api"
import { teams } from "@/lib/teams"
import { useNews } from "@/lib/use-news"
import { useScreenOn } from "@/lib/use-screen-on"
import { useRoomSounds } from "@/lib/use-sounds"
import { cn } from "@/lib/utils"

/** View only. It never shows a movie, because everyone can see it. */
export function Component() {
  const code = useParams().code!.toUpperCase()
  const query = useQuery(roomQuery(code))
  useScreenOn()
  useRoomSounds(query.data)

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
    <>
      <title>{`Room ${code} · Humspace`}</title>
      <Reconnecting room={query} />
      <BigScreen room={query.data} />
    </>
  )
}

function BigScreen({ room }: { room: Room }) {
  const isNew = useNews(room.game && !room.game.ended ? room.game.id : null, 4000)
  return room.game ? <TvGame key={room.game.id} room={room} game={room.game} isNew={isNew} /> : <Gathering room={room} />
}

function Gathering({ room: { code, players } }: { room: Room }) {
  return (
    <main className="relative isolate grid min-h-dvh grid-rows-[1fr_auto] gap-[2vmin] overflow-hidden bg-stage p-[2vmin] text-white">
      <Backdrop />
      <div className="grid gap-[2vmin] landscape:grid-cols-[1fr_auto_1fr]">
        <TeamPanel team="red" players={players.filter((p) => p.team === "red")} />
        <div className="row-start-1 grid place-content-center justify-items-center gap-[2vmin] px-[2vmin] text-center landscape:col-start-2">
          <h1 className="text-[max(1.75rem,8vmin)] leading-none font-extrabold">Scan to play</h1>
          <QRCodeSVG value={new URL(`/room/${code}`, window.location.origin).href} title="Code to join the game" marginSize={3} className="h-auto w-[52vmin] rounded-[3vmin]" />
          <p className="text-[max(1rem,3.6vmin)] leading-none text-white/85">{window.location.host}</p>
          <p className="font-display text-[max(3rem,16vmin)] leading-[0.8] font-extrabold tracking-[0.15em] text-marigold">{code}</p>
        </div>
        <TeamPanel team="blue" players={players.filter((p) => p.team === "blue")} />
      </div>
      <footer className="flex justify-center text-[max(0.875rem,2.4vmin)]">
        <SoundButton />
      </footer>
    </main>
  )
}

function TeamPanel({ team, players }: { team: Team; players: Player[] }) {
  return (
    <section className={cn("rounded-[3vmin] p-[3vmin] text-center landscape:row-start-1", teams[team].className)}>
      <h2 className="text-[max(2rem,9vmin)] leading-tight font-extrabold">{teams[team].name}</h2>
      {/* Smaller names when there are many, so that they all fit. */}
      <ul className={cn("font-display leading-tight font-semibold", players.length > 8 ? "text-[max(0.875rem,3.4vmin)]" : "text-[max(1.125rem,6vmin)]")}>
        {players.map((player) => (
          <li key={player.id} className="animate-[pop_0.5s_ease-out_both] break-words">
            {player.name}
          </li>
        ))}
      </ul>
    </section>
  )
}
