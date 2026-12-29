import { useSpeaker } from "@/lib/use-sounds"
import { RoomCodeForm } from "@/components/room-code-form"

/** The TV never signs in. It shows only what the whole room may see. */
export function Component() {
  useSpeaker()
  return (
    <main className="mx-auto grid min-h-dvh max-w-xl content-center gap-8 p-6">
      <title>The big screen · Humspace</title>
      <div className="space-y-2">
        <h1 className="text-4xl font-bold">This is the big screen</h1>
        <p className="text-lg text-muted-foreground">Type the four letters from the host's phone.</p>
      </div>
      <RoomCodeForm to="/tv/" label="Room code" />
    </main>
  )
}
