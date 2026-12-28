import { Link } from "react-router"

import { Message } from "@/components/message"
import { buttonVariants } from "@/components/ui/button"

/** The room closed, or the code was wrong. The server does not say which, so that nobody can search for rooms. */
export function RoomGone({ to = "/", action = "Go to the first page" }: { to?: string; action?: string }) {
  return (
    <Message title="There is no open room with this code">
      <p>Check the four letters with your host. A room closes when the host ends it, or after 12 hours.</p>
      <Link to={to} className={buttonVariants({ size: "lg" })}>
        {action}
      </Link>
    </Message>
  )
}
