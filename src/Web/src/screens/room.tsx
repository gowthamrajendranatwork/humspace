import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { X } from "lucide-react"
import { useState } from "react"
import { useNavigate, useParams } from "react-router"

import { BreakButton } from "@/components/break-button"
import { FinalScore } from "@/components/final-score"
import { JoinForm } from "@/components/join-form"
import { MovieQueue } from "@/components/movie-queue"
import { PhoneGame } from "@/components/phone-game"
import { RoomGone } from "@/components/room-gone"
import { Reconnecting, RoomLoading } from "@/components/room-loading"
import { ShareButton } from "@/components/share-button"
import { StartGame } from "@/components/start-game"
import { Button } from "@/components/ui/button"
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from "@/components/ui/dialog"
import { toast } from "@/components/ui/toast"
import { api, hasStatus, openRoomsQuery, roomQuery, type Player, type Room, type Team } from "@/lib/api"
import { teamIds, teams } from "@/lib/teams"

export function Component() {
  const code = useParams().code!.toUpperCase()
  const query = useQuery(roomQuery(code))
  const client = useQueryClient()
  const remove = useMutation({
    mutationFn: (id: string) => api.removePlayer(code, id),
    onSuccess: () => client.invalidateQueries({ queryKey: roomQuery(code).queryKey }),
    onError: () => toast.add({ type: "error", title: "That did not work. Please try again." }),
  })

  const room = query.data
  if (!room) {
    return <RoomLoading room={query} />
  }
  if (hasStatus(query.error, 404)) {
    return <RoomGone />
  }
  const me = room.players.find((p) => p.id === room.me)
  const playing = room.game && !room.game.ended ? room.game : null

  return (
    <div className="space-y-8">
      <title>{`Room ${code} · Humspace`}</title>
      <Reconnecting room={query} />
      <h1 className="sr-only">Room {code}</h1>

      {playing ? (
        <PhoneGame room={room} game={playing} me={me} />
      ) : (
        room.game && <FinalScore game={room.game} />
      )}

      {me ? (
        !playing && <Me code={code} me={me} onLeave={() => remove.mutate(me.id)} />
      ) : (
        <section className="space-y-4">
          <h2 className="text-2xl font-bold">{room.isHost ? "Join your own game" : "Join the game"}</h2>
          <JoinForm code={code} playing={playing !== null} />
        </section>
      )}

      {room.isHost && !playing && <StartGame room={room} />}
      {me && <MovieQueue room={room} me={me} />}
      {room.isHost && !playing && <BigScreen room={room} />}

      <section className="space-y-4">
        <h2 className="text-xl font-semibold">Who is playing</h2>
        <div className="grid grid-cols-2 gap-3">
          {teamIds.map((team) => (
            <TeamList key={team} team={team} room={room} me={me} onRemove={room.isHost ? (player) => remove.mutate(player.id) : undefined} />
          ))}
        </div>
      </section>

      {room.isHost && playing && <BigScreen room={room} />}
      {me && playing && (
        <Button variant="outline" size="lg" className="w-full" onClick={() => remove.mutate(me.id)}>
          Leave the room
        </Button>
      )}
      {room.isHost && <CloseRoom code={code} />}
    </div>
  )
}

function Me({ code, me, onLeave }: { code: string; me: Player; onLeave: () => void }) {
  const [open, setOpen] = useState(false)
  return (
    <section className={`space-y-4 rounded-3xl p-6 ${teams[me.team].className}`}>
      <div>
        <h2 className="text-4xl leading-tight font-extrabold break-words">{me.name}</h2>
        <p className="text-lg">{teams[me.team].name} team. Waiting for the host to start.</p>
      </div>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogTrigger render={<Button variant="link" className="h-11 px-0 text-base text-white underline" />}>Change name or team</DialogTrigger>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Change name or team</DialogTitle>
          </DialogHeader>
          <JoinForm code={code} player={me} playing={false} onJoined={() => setOpen(false)} />
          <DialogClose render={<Button variant="ghost" size="lg" onClick={onLeave} />}>Leave the room</DialogClose>
        </DialogContent>
      </Dialog>
    </section>
  )
}

function BigScreen({ room }: { room: Room }) {
  return (
    <section className="space-y-4 rounded-3xl border bg-card p-6">
      <h2 className="text-xl font-semibold">Show the code on the big screen</h2>
      <p>
        On the TV or laptop, open <strong className="break-all">{window.location.host}/tv</strong> and type
      </p>
      <p className="font-display text-5xl leading-none font-extrabold tracking-[0.2em]">{room.code}</p>
      <p className="text-muted-foreground">Everyone scans it there and picks a team. Someone who can't scan can use a link.</p>
      <ShareButton path={`/room/${room.code}`} text="Join our Dumb Charades game">
        Send the link
      </ShareButton>
    </section>
  )
}

function TeamList({ team, room, me, onRemove }: { team: Team; room: Room; me?: Player; onRemove?: (player: Player) => void }) {
  const players = room.players.filter((p) => p.team === team)
  return (
    <div className="overflow-hidden rounded-2xl border bg-card">
      <h3 className={`px-4 py-2 font-display text-lg font-bold ${teams[team].className}`}>
        {teams[team].name} · {players.length}
      </h3>
      {players.length === 0 ? (
        <p className="p-4 text-muted-foreground">Nobody yet</p>
      ) : (
        <ul className="divide-y">
          {players.map((player) => (
            <li key={player.id} className="flex min-h-12 flex-wrap items-center justify-between gap-x-1 pl-4">
              <span className="min-w-0 flex-1 py-2 break-words">
                {player.name}
                {player.id === room.me && <span className="text-muted-foreground"> (you)</span>}
                {player.onBreak && <span className="block text-sm text-muted-foreground">Taking a break</span>}
              </span>
              {(room.isHost || me?.team === team) && <BreakButton code={room.code} player={player} />}
              {onRemove && player.id !== room.me && <Remove player={player} onRemove={() => onRemove(player)} />}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

function Remove({ player, onRemove }: { player: Player; onRemove: () => void }) {
  return (
    <Dialog>
      <DialogTrigger render={<Button variant="ghost" size="icon" className="shrink-0" aria-label={`Remove ${player.name}`} />}>
        <X aria-hidden="true" />
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Remove {player.name}?</DialogTitle>
          <DialogDescription>They can come back by scanning the code again.</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <DialogClose render={<Button variant="outline" />}>Cancel</DialogClose>
          <DialogClose render={<Button onClick={onRemove} />}>Remove</DialogClose>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}

function CloseRoom({ code }: { code: string }) {
  const navigate = useNavigate()
  const client = useQueryClient()
  const close = useMutation({
    mutationFn: () => api.closeRoom(code),
    onSuccess: async () => {
      void client.invalidateQueries({ queryKey: openRoomsQuery.queryKey })
      await navigate("/host")
    },
    onError: () => toast.add({ type: "error", title: "The room is still open. Please try again." }),
  })
  return (
    <Dialog>
      <DialogTrigger render={<Button variant="destructive" size="lg" className="w-full" />}>Close the room</DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Close room {code}?</DialogTitle>
          <DialogDescription>It closes for everyone, and it can't be opened again.</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <DialogClose render={<Button variant="outline" />}>Keep it open</DialogClose>
          <Button onClick={() => close.mutate()} disabled={close.isPending}>
            Close for everyone
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
