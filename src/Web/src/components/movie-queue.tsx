import { useQuery } from "@tanstack/react-query"
import { X } from "lucide-react"
import { useState } from "react"

import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { api, hasStatus, moviesQuery, type Player, type Room } from "@/lib/api"
import { findMovies } from "@/lib/find-movies"
import { languages } from "@/lib/languages"
import { teams } from "@/lib/teams"
import { useRoomChange } from "@/lib/use-room-change"

const maxForOnePlayer = 20

/** The movies that your team keeps for the other team to act. */
export function MovieQueue({ room, me }: { room: Room; me: Player }) {
  const [text, setText] = useState("")
  const movies = useQuery({ ...moviesQuery(room.language), enabled: text !== "" })
  const add = useRoomChange(
    room.code,
    (movie: { movieId: string } | { title: string }) => api.queueMovie(room.code, movie),
    (error) => (hasStatus(error, 409) ? "Your team already has that movie, or it was played tonight." : undefined),
  )
  const remove = useRoomChange(room.code, (id: string) => api.unqueueMovie(room.code, id))
  const other = teams[me.team === "red" ? "blue" : "red"].name
  const { name: language, tag, hint } = languages[room.language]
  const title = text.trim()
  const found = findMovies(movies.data ?? [], title)
  const full = room.queue.filter((q) => q.mine).length >= maxForOnePlayer
  const playing = room.game !== null && !room.game.ended
  const choose = (movie: { movieId: string } | { title: string }) => add.mutate(movie, { onSuccess: () => setText("") })

  return (
    <section className="space-y-4 rounded-3xl border bg-card p-6">
      <h2 className="text-xl font-semibold">{language} movies for {other} to act</h2>
      <p>
        {playing ? "Your whole team sees this list." : "Only you see the movies you add, until the game starts."} Keep it away from {other}. When it's empty,
        they get movies from our list.
      </p>
      {full ? (
        <p>You added {maxForOnePlayer} movies. Remove one to add another.</p>
      ) : (
        <div className="space-y-2">
          <Label htmlFor="movie">Add a movie</Label>
          <Input
            id="movie"
            value={text}
            onChange={(e) => setText(e.target.value)}
            maxLength={120}
            autoComplete="off"
            autoCorrect="off"
            placeholder={hint}
          />
          {title && (
            <ul aria-label="Movies to add" className="divide-y rounded-2xl border">
              {found.map((movie) => (
                <li key={movie.id}>
                  <Choice onClick={() => choose({ movieId: movie.id })} disabled={add.isPending}>
                    <span lang={tag} className="block font-semibold">
                      {movie.title}
                    </span>
                    <span className="block text-sm text-muted-foreground">
                      {movie.letters === movie.title ? movie.year : `${movie.letters}, ${movie.year}`}
                    </span>
                  </Choice>
                </li>
              ))}
              <li>
                <Choice onClick={() => choose({ title })} disabled={add.isPending}>
                  Add “{title}” as you typed it
                </Choice>
              </li>
            </ul>
          )}
        </div>
      )}
      {room.queue.length > 0 && (
        <ul aria-label={`Waiting for ${other}`} className="divide-y rounded-2xl border">
          {room.queue.map((queued) => (
            <li key={queued.id} className="flex min-h-12 items-center justify-between gap-2 pl-4">
              <span lang={tag} className="min-w-0 py-2 break-words">
                {queued.title}
              </span>
              <Button variant="ghost" size="icon" className="shrink-0" aria-label={`Remove ${queued.title}`} onClick={() => remove.mutate(queued.id)}>
                <X aria-hidden="true" />
              </Button>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

const Choice = (props: React.ComponentProps<"button">) => (
  <button
    type="button"
    {...props}
    className="min-h-12 w-full rounded-2xl px-4 py-2 text-left break-words outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring disabled:opacity-60"
  />
)
