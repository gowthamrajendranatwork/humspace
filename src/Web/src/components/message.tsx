import type { ReactNode } from "react"

/** A whole-screen message: nothing here yet, not found, or something went wrong. */
export function Message({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="flex flex-col items-center gap-3 py-16 text-center">
      <h1 className="text-2xl font-bold">{title}</h1>
      <div className="flex max-w-sm flex-col items-center gap-4 text-base text-muted-foreground">{children}</div>
    </div>
  )
}
