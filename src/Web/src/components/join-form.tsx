import { Form } from "@base-ui/react/form"
import { useMutation, useQueryClient } from "@tanstack/react-query"
import { useRef } from "react"

import { Button } from "@/components/ui/button"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { api, hasStatus, newest, roomQuery, type Join, type Player, type Team } from "@/lib/api"
import { teamIds, teams } from "@/lib/teams"
import { cn } from "@/lib/utils"

type Props = {
  code: string
  player?: Player
  playing: boolean
  onJoined?: () => void
}

/** Type a name, tap a team, and you are in. A player who has joined can change both. Sending it twice is safe. */
export function JoinForm({ code, player, playing, onJoined }: Props) {
  const join = useJoin(code, onJoined)
  const form = useRef<HTMLFormElement>(null)
  // Enter in the name field sends the form too, without a team. A newcomer has to choose one.
  const tapped = useRef(player?.team)
  const send = (team: Team) => {
    tapped.current = team
    form.current?.requestSubmit()
    tapped.current = player?.team
  }

  return (
    <Form<{ name: string }> ref={form} className="space-y-5" onFormSubmit={({ name }) => tapped.current && join.mutate({ name: name.trim(), team: tapped.current })}>
      <Field name="name">
        <FieldLabel>Your name</FieldLabel>
        <Input required maxLength={20} pattern=".*\S.*" autoComplete="given-name" defaultValue={player?.name} className="h-14 text-xl" />
        <FieldError>Type a name, so your team knows it is you.</FieldError>
      </Field>
      <JoinProblem error={join.error} />
      {player ? (
        <div className="space-y-2">
          <Button size="lg" className="w-full" disabled={join.isPending} onClick={() => send(player.team)}>
            Save
          </Button>
          {teamIds
            .filter((id) => id !== player.team)
            .map((id) => (
              <Button key={id} variant="link" className="w-full" disabled={join.isPending} onClick={() => send(id)}>
                Move to {teams[id].name}
              </Button>
            ))}
        </div>
      ) : (
        <div className="space-y-2">
          <p className="font-medium">{playing ? "Tap your team and play along" : "Tap your team"}</p>
          <div className="grid grid-cols-2 gap-3">
            {teamIds.map((id) => (
              <Button
                key={id}
                aria-label={`Join ${teams[id].name}`}
                className={cn("h-28 rounded-3xl font-display text-4xl font-extrabold hover:opacity-90", teams[id].className)}
                disabled={join.isPending}
                onClick={() => send(id)}
              >
                {teams[id].name}
              </Button>
            ))}
          </div>
        </div>
      )}
    </Form>
  )
}

function useJoin(code: string, onJoined?: () => void) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: Join) => api.join(code, input),
    onSuccess: (room) => {
      client.setQueryData(roomQuery(code).queryKey, (held) => newest(held, room))
      onJoined?.()
    },
  })
}

function JoinProblem({ error }: { error: Error | null }) {
  if (!error) {
    return null
  }
  return (
    <p role="alert" className="text-destructive">
      {hasStatus(error, 409)
        ? "Teams stay the same during a game, and a room holds 30 players."
        : hasStatus(error, 404)
          ? "This room has closed. Ask your host for a new code."
          : "That did not work. Please try again."}
    </p>
  )
}
