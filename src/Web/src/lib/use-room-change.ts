import { useMutation, useQueryClient } from "@tanstack/react-query"

import { toast } from "@/components/ui/toast"
import { newest, roomQuery, type Room } from "@/lib/api"

/** For every change that returns the room. The screen shows the new state at once, without waiting for the next question. */
export function useRoomChange<T>(code: string, change: (input: T) => Promise<Room>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSuccess: (room) => {
      client.setQueryData(roomQuery(code).queryKey, (held) => newest(held, room))
    },
    onError: () => toast.add({ type: "error", title: "That did not work. Please try again." }),
  })
}
