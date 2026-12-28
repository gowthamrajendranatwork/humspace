import type { Movie } from "@/lib/api"

/**
 * People write the same Tamil title in many ways with English letters: Enthiran, Endhiran, Enthiraan. This brings the
 * usual ones together. It is only for finding, never for showing.
 */
const fold = (text: string) =>
  text
    .toLowerCase()
    .replace(/[^\p{L}\p{M}\p{N}]/gu, "")
    .replace(/ee/g, "i")
    .replace(/oo/g, "u")
    .replace(/zh/g, "l")
    .replace(/ch|sh|c/g, "s")
    .replace(/[dt]h?/g, "t")
    .replace(/[gk]h?/g, "k")
    .replace(/[bp]h?/g, "p")
    .replace(/w/g, "v")
    .replace(/(.)\1+/gu, "$1")

/** The best few matches, with those that start the same way first. */
export function findMovies(movies: Movie[], text: string, max = 5) {
  const wanted = fold(text)
  if (!wanted) {
    return []
  }
  const places = movies.flatMap((movie) => {
    const found = [fold(movie.title), fold(movie.letters)].map((name) => name.indexOf(wanted)).filter((at) => at >= 0)
    return found.length ? [{ movie, at: Math.min(...found) }] : []
  })
  return places
    .toSorted((a, b) => a.at - b.at || a.movie.letters.localeCompare(b.movie.letters))
    .slice(0, max)
    .map(({ movie }) => movie)
}
