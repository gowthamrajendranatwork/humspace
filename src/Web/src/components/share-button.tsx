import { Share2 } from "lucide-react"

import { Button } from "@/components/ui/button"
import { toast } from "@/components/ui/toast"

/** Opens the phone's own share menu, with WhatsApp and the rest. Where there is none, it copies the link. */
export function ShareButton({ path, text, children }: { path: string; text: string; children: string }) {
  async function share() {
    const url = new URL(path, window.location.origin).href
    try {
      if ("share" in navigator) {
        await navigator.share({ text, url })
      } else {
        await window.navigator.clipboard.writeText(url)
        toast.add({ type: "success", title: "Link copied" })
      }
    } catch (error) {
      // Closing the share menu also ends here, and that is not a problem.
      if (!(error instanceof DOMException && error.name === "AbortError")) {
        toast.add({ type: "error", title: "The link could not be shared", description: url })
      }
    }
  }

  return (
    <Button variant="outline" size="lg" onClick={() => void share()}>
      <Share2 aria-hidden="true" />
      {children}
    </Button>
  )
}
