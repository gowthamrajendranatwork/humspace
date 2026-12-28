import { Form } from "@base-ui/react/form"
import { useMutation, useQueryClient } from "@tanstack/react-query"
import { useState } from "react"

import { Button } from "@/components/ui/button"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { api, hasStatus, newest, roomQuery, type Join, type Player, type Team } from "@/lib/api"
import { teamIds, teams } from "@/lib/teams"
import { cn } from "@/lib/utils"

type Props = {
  code: string
  /** Set when the player scanned one team's code. Without it, the form asks. */
  team?: Team
  player?: Player
  onJoined?: () => void
}

/** Joins the room, or changes a player's name or team. Sending it twice is safe. */
export function JoinForm({ code, team: scanned, player, onJoined }: Props) {
  const [team, setTeam] = useState(scanned ?? player?.team)
  const join = useJoin(code, onJoined)

  return (
    <Form<{ name: string }> className="space-y-5" onFormSubmit={({ name }) => team && join.mutate({ name: name.trim(), team })}>
      <Field name="name">
        <FieldLabel>Your name</FieldLabel>
        <Input required maxLength={20} pattern=".*\S.*" autoComplete="given-name" defaultValue={player?.name} />
        <FieldError>Type a name, so your team knows it is you.</FieldError>
      </Field>
      {!scanned && (
        <fieldset className="space-y-2">
          <legend className="text-sm font-medium">Your team</legend>
          <div className="grid grid-cols-2 gap-3">
            {teamIds.map((id) => (
              <label
                key={id}
                className={cn(
                  "flex h-14 cursor-pointer items-center justify-center gap-2 rounded-xl text-lg font-semibold has-focus-visible:ring-3 has-focus-visible:ring-ring",
                  teams[id].className,
                  "has-checked:outline-3 has-checked:outline-offset-2 has-checked:outline-foreground",
                )}
              >
                <input type="radio" name="team" value={id} required checked={team === id} onChange={() => setTeam(id)} className="size-4 accent-white" />
                {teams[id].name}
              </label>
            ))}
          </div>
        </fieldset>
      )}
      <JoinProblem error={join.error} />
      <Button type="submit" size="lg" disabled={join.isPending} className={cn("w-full", team && teams[team].className)}>
        {join.isPending ? "One moment…" : player ? "Save" : team ? `Join the ${teams[team].name} team` : "Join"}
      </Button>
    </Form>
  )
}

export function useJoin(code: string, onJoined?: () => void) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: Join) => api.join(code, input),
    onSuccess: (room) => {
      client.setQueryData(roomQuery(code).queryKey, (held) => newest(held, room))
      onJoined?.()
    },
  })
}

export function JoinProblem({ error }: { error: Error | null }) {
  if (!error) {
    return null
  }
  return (
    <p role="alert" className="text-destructive">
      {hasStatus(error, 409)
        ? "Teams stay the same during a game, and a room holds 30 players. Try your own team's code."
        : hasStatus(error, 404)
          ? "This room has closed. Ask your host for a new code."
          : "That did not work. Please try again."}
    </p>
  )
}
