import { useEffect } from "react"

/** Stops a screen from going dark in the middle of the party. Not every browser can, and then nothing happens. */
export function useScreenOn() {
  useEffect(() => {
    // The browser drops the lock when someone opens another tab, so ask again when they return.
    const keepOn = () => {
      if (document.visibilityState === "visible") {
        void navigator.wakeLock?.request("screen").catch(() => undefined)
      }
    }
    keepOn()
    document.addEventListener("visibilitychange", keepOn)
    return () => document.removeEventListener("visibilitychange", keepOn)
  }, [])
}
