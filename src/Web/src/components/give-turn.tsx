import { useState } from "react"

import { Button } from "@/components/ui/button"
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogTrigger } from "@/components/ui/dialog"
import type { Move, Player } from "@/lib/api"

type Act = (move: Move, playerId?: string) => void

/** Anyone on the team, or the host, can hand the turn to a player who is there. */
export function GiveTurn({ act, players, label, className }: { act: Act; players: Player[]; label: string; className?: string }) {
  const [open, setOpen] = useState(false)
  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger render={<Button variant="outline" className={className} />}>{label}</DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Who acts?</DialogTitle>
        </DialogHeader>
        <ul className="space-y-2">
          {players.map((player) => (
            <li key={player.id}>
              <Button
                size="lg"
                variant="outline"
                className="w-full"
                onClick={() => {
                  act("giveTo", player.id)
                  setOpen(false)
                }}
              >
                {player.name}
                {player.onBreak && " (on a break)"}
              </Button>
            </li>
          ))}
        </ul>
      </DialogContent>
    </Dialog>
  )
}
