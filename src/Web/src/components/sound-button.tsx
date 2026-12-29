import { Volume2, VolumeX } from "lucide-react"

import { speaker } from "@/lib/speaker"
import { useSpeaker } from "@/lib/use-sounds"
import { cn } from "@/lib/utils"

/** After a reload, a browser stays silent until someone touches the page. Then this button stands out and says so. */
export function SoundButton() {
  const state = useSpeaker()
  if (state === "none") {
    return null
  }
  const Icon = state === "on" ? Volume2 : VolumeX
  return (
    <button
      type="button"
      // Without this, the press would first unblock the sound and then switch it off.
      onPointerDown={(e) => e.nativeEvent.stopPropagation()}
      onKeyDown={(e) => e.nativeEvent.stopPropagation()}
      onClick={speaker.toggle}
      className={cn(
        "inline-flex items-center gap-2 rounded-full px-3 py-1 outline-none focus-visible:ring-3 focus-visible:ring-white",
        state === "blocked" && "bg-marigold font-semibold text-stage",
      )}
    >
      <Icon aria-hidden="true" className="size-[1.25em]" />
      {{ on: "Sound is on", off: "Sound is off", blocked: "Turn on the sound" }[state]}
    </button>
  )
}
