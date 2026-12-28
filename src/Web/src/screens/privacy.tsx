import type { ReactNode } from "react"

const contact = "Gowtham.Rajendran.At.Work@Gmail.com"

/** Keep this true: when the app stores something new, or keeps it longer, change this page in the same pull request. */
export function Component() {
  return (
    <article className="space-y-6">
      <title>Privacy · Humspace</title>
      <div className="space-y-2">
        <h1 className="text-4xl leading-tight font-extrabold">Privacy</h1>
        <p className="text-muted-foreground">Last changed on December 28, 2026</p>
      </div>
      <p className="text-lg">Humspace is a small site for family party games. We keep only what a game needs. There are no ads, and we never sell your data.</p>

      <Part title="If you play">
        <li>We keep the name you type, your team, and what happens in the game.</li>
        <li>Everyone in the room sees your name, also on the TV. Anyone with the room code can open the room.</li>
        <li>You need no account, and we don't ask for your email address.</li>
        <li>A room and its names are kept for about a week after the party. We delete them the next time someone opens a room after that.</li>
        <li>Movie titles that you type, and the results of games, stay without your name.</li>
      </Part>

      <Part title="If you host">
        <li>You sign in with Google. Google gives us your name, your email address, your profile picture's address and an ID for your account.</li>
        <li>We keep your name, your email address and that ID, but not the picture, to know who may host and how many games you started. We use them for nothing else.</li>
        <li>We can't see your Google password, your mail or anything else in your Google account.</li>
        <li>We keep them until you ask us to delete them.</li>
      </Part>

      <Part title="Cookies and technical records">
        <li>One cookie recognizes your phone for 30 days, so you can come back to your game. Another keeps a host signed in. We use no cookies to follow you to other sites.</li>
        <li>To find faults, we record requests to the site for up to 90 days.</li>
      </Part>

      <Part title="Who else handles your data">
        <li>The site and its database run on Microsoft Azure. Deleted data stays in the backups for up to 35 days.</li>
        <li>Google handles the sign-in of hosts.</li>
        <li>We share your data with nobody else, unless the law requires it.</li>
      </Part>

      <section className="space-y-2">
        <h2 className="text-2xl font-bold">Questions, or delete my data</h2>
        <p>
          Write to{" "}
          <a href={`mailto:${contact}`} className="break-all underline underline-offset-4">
            {contact}
          </a>
          .
        </p>
      </section>
    </article>
  )
}

const Part = ({ title, children }: { title: string; children: ReactNode }) => (
  <section className="space-y-2">
    <h2 className="text-2xl font-bold">{title}</h2>
    <ul className="list-disc space-y-2 pl-5">{children}</ul>
  </section>
)
