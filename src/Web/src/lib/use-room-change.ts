import { useMutation, useQueryClient } from "@tanstack/react-query"

import { toast } from "@/components/ui/toast"
import { newest, roomQuery, type Room } from "@/lib/api"

/** For every change that returns the room. The screen shows the new state at once, without waiting for the next question. */
export function useRoomChange<T>(code: string, change: (input: T) => Promise<Room>, explain?: (error: Error) => string | undefined) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSuccess: (room) => {
      client.setQueryData(roomQuery(code).queryKey, (held) => newest(held, room))
    },
    onError: (error) => toast.add({ type: "error", title: explain?.(error) ?? "That did not work. Please try again." }),
  })
}
