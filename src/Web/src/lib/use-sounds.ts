import { useEffect, useRef, useSyncExternalStore } from "react"

import type { Room } from "@/lib/api"
import { soundFor } from "@/lib/sound-for"
import { speaker } from "@/lib/speaker"

/** Any touch or key on this page unblocks the sound, for example typing the room code. */
export function useSpeaker() {
  useEffect(() => {
    speaker.wake()
    document.addEventListener("pointerdown", speaker.wake)
    document.addEventListener("keydown", speaker.wake)
    return () => {
      document.removeEventListener("pointerdown", speaker.wake)
      document.removeEventListener("keydown", speaker.wake)
    }
  }, [])
  return useSyncExternalStore(speaker.subscribe, speaker.state)
}

/** Plays what happened since the last time this screen heard about the room. */
export function useRoomSounds(room: Room | undefined) {
  const before = useRef(room)
  useEffect(() => {
    const sound = room && before.current && soundFor(before.current, room)
    before.current = room
    if (sound) {
      speaker.play(sound)
    }
  }, [room])
}

/** The rhythm under the acting. It gets faster in the last half minute, and the last ten seconds tick. */
export function useTurnSounds(acting: boolean, left: number | null) {
  const hurry = left !== null && left <= 30
  useEffect(() => (acting ? speaker.startBeat(hurry) : undefined), [acting, hurry])
  useEffect(() => {
    if (acting && left !== null && left > 0 && left <= 10) {
      speaker.play("tick")
    }
  }, [acting, left])
}
