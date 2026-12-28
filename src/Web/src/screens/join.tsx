import { useQuery } from "@tanstack/react-query"
import { Link, Navigate, useNavigate, useParams } from "react-router"

import { JoinForm, JoinProblem, useJoin } from "@/components/join-form"
import { Message } from "@/components/message"
import { RoomLoading } from "@/components/room-loading"
import { Button, buttonVariants } from "@/components/ui/button"
import { roomQuery, type Player, type Team } from "@/lib/api"
import { isTeam, teams } from "@/lib/teams"

/** Where the two QR codes on the TV lead. */
export function Component() {
  const params = useParams()
  const code = params.code!.toUpperCase()
  const room = useQuery(roomQuery(code))
  const navigate = useNavigate()
  const { team } = params
  const toRoom = `/room/${code}`

  if (!room.data) {
    return <RoomLoading room={room} />
  }
  const me = room.data.players.find((p) => p.id === room.data.me)
  if (!isTeam(team) || me?.team === team) {
    return <Navigate to={toRoom} replace />
  }

  if (me && room.data.game && !room.data.game.ended) {
    return (
      <Message title={`You are on the ${teams[me.team].name} team`}>
        <p>Teams stay the same during a game. You can switch when it ends.</p>
        <Link to={toRoom} className={buttonVariants({ size: "lg" })}>
          Back to the game
        </Link>
      </Message>
    )
  }

  return (
    <div className="space-y-6">
      <title>Join the game · Humspace</title>
      <p className={`rounded-2xl px-6 py-8 font-display text-4xl font-extrabold ${teams[team].className}`}>{teams[team].name} team</p>
      {me ? (
        <Move code={code} me={me} to={team} onDone={() => void navigate(toRoom, { replace: true })} />
      ) : (
        <>
          <h1 className="sr-only">Join the {teams[team].name} team</h1>
          <JoinForm code={code} team={team} onJoined={() => void navigate(toRoom, { replace: true })} />
        </>
      )}
    </div>
  )
}

/** Someone scanned the wrong code first, or changed their mind. */
function Move({ code, me, to, onDone }: { code: string; me: Player; to: Team; onDone: () => void }) {
  const join = useJoin(code, onDone)
  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-bold">
        {me.name}, move to {teams[to].name}?
      </h1>
      <p className="text-muted-foreground">You are on the {teams[me.team].name} team now.</p>
      <JoinProblem error={join.error} />
      <Button size="lg" className={`w-full ${teams[to].className}`} disabled={join.isPending} onClick={() => join.mutate({ name: me.name, team: to })}>
        Move to {teams[to].name}
      </Button>
      <Button size="lg" variant="outline" className="w-full" onClick={onDone}>
        Stay on {teams[me.team].name}
      </Button>
    </div>
  )
}
