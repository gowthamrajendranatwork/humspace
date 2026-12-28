import { useMutation, useQueryClient } from "@tanstack/react-query"
import { Coffee, Play } from "lucide-react"

import { Button } from "@/components/ui/button"
import { toast } from "@/components/ui/toast"
import { api, roomQuery, type Player } from "@/lib/api"

/** For yourself, or for a teammate who went to look after the children. */
export function BreakButton({ code, player }: { code: string; player: Player }) {
  const client = useQueryClient()
  const change = useMutation({
    mutationFn: () => api.setBreak(code, player.id, !player.onBreak),
    onSuccess: () => client.invalidateQueries({ queryKey: roomQuery(code).queryKey }),
    onError: () => toast.add({ type: "error", title: "That did not work. Please try again." }),
  })
  return (
    <Button
      variant="ghost"
      size="icon"
      aria-label={player.onBreak ? `${player.name} is back` : `${player.name} takes a break`}
      onClick={() => change.mutate()}
      disabled={change.isPending}
    >
      {player.onBreak ? <Play aria-hidden="true" /> : <Coffee aria-hidden="true" />}
    </Button>
  )
}
