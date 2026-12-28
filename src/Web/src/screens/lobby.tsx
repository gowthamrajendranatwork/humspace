import { Link } from "react-router"

import { RoomCodeForm } from "@/components/room-code-form"
import { ShareButton } from "@/components/share-button"
import { buttonVariants } from "@/components/ui/button"
import { cn } from "@/lib/utils"

export function Component() {
  return (
    <div className="space-y-8">
      <title>Humspace · Party games for the whole family</title>
      <section className="overflow-hidden rounded-3xl bg-stage text-white">
        <Marquee />
        <div className="space-y-5 px-6 pt-5 pb-7">
          <div className="space-y-2">
            <p lang="ta" className="font-display text-lg font-medium text-marigold">
              தமிழ் சினிமா
            </p>
            <h1 className="text-5xl leading-[0.95] font-extrabold text-balance">Dumb Charades</h1>
            <p className="max-w-sm text-lg leading-snug text-white/80">Act out a Tamil movie without a word. Your team guesses, the other team referees.</p>
          </div>
          <Link to="/host" className={cn(buttonVariants({ size: "lg" }), "w-full bg-marigold text-stage hover:bg-marigold/85")}>
            Host a game
          </Link>
          <p className="text-sm text-white/70">You need two teams with a phone each, and a TV or laptop everyone can see.</p>
        </div>
      </section>

      <RoomCodeForm to="/room/" label="Join with a code" />

      <div className="flex flex-wrap items-center justify-between gap-3 border-t pt-6">
        <ShareButton path="/" text="Dumb Charades with Tamil movies">
          Share this game
        </ShareButton>
        <Link to="/tv" className={buttonVariants({ variant: "link", size: "lg" })}>
          This is the TV
        </Link>
      </div>
      <Link to="/privacy" className="inline-block py-2 text-sm text-muted-foreground underline underline-offset-4">
        Privacy
      </Link>
    </div>
  )
}

/** The bulbs around a cinema sign. */
function Marquee() {
  return <div aria-hidden="true" className="h-4 bg-[radial-gradient(circle,var(--marigold)_0_3px,transparent_3.5px)] bg-[length:18px_16px] bg-center" />
}
