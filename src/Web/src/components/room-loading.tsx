import type { UseQueryResult } from "@tanstack/react-query"

import { Message } from "@/components/message"
import { RoomGone } from "@/components/room-gone"
import { hasStatus, type Room } from "@/lib/api"

/** What to show while there is no room on the screen yet. Once there is one, it stays, whatever happens to the network. */
export function RoomLoading({ room, retryTo }: { room: UseQueryResult<Room>; retryTo?: string }) {
  if (hasStatus(room.error, 404)) {
    return retryTo ? <RoomGone to={retryTo} action="Type the code again" /> : <RoomGone />
  }
  if (hasStatus(room.error, 429)) {
    return (
      <Message title="Too many wrong codes">
        <p>Wait five minutes, then this page opens the room by itself.</p>
      </Message>
    )
  }
  return (
    <div role="status" className="py-16 text-center text-muted-foreground">
      {room.isError ? "We can't reach the server. Trying again…" : "Opening the room…"}
    </div>
  )
}

/** Says when the screen may be out of date. */
export function Reconnecting({ room }: { room: UseQueryResult<Room> }) {
  const lost = room.data && (room.isError || room.isPaused || room.failureCount > 1)
  return (
    <div role="status" className="pointer-events-none fixed inset-x-0 top-3 z-40 flex justify-center">
      {lost && <span className="rounded-full bg-marigold px-4 py-2 text-sm font-medium text-stage shadow-lg">Reconnecting…</span>}
    </div>
  )
}
