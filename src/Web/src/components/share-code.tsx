import { ShareButton } from "@/components/share-button"

/** A new tester code. The server keeps only a fingerprint of it, so this is the one time anyone can read it. */
export function ShareCode({ code }: { code: string }) {
  return (
    <div role="status" className="space-y-3 rounded-2xl bg-stage p-5 text-white">
      <p className="font-display text-4xl leading-none font-extrabold tracking-wider text-marigold">{code}</p>
      <p>Send it now. It can't be shown again.</p>
      <div className="text-foreground">
        <ShareButton path="/host" text={`Your tester code for Dumb Charades is ${code}. Sign in here and type it:`}>
          Send the code
        </ShareButton>
      </div>
    </div>
  )
}
