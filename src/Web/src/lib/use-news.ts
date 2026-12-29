import { useEffect, useState } from "react"

/** True for a while after `id` changes. What was already there when the screen opened is no news. */
export function useNews(id: string | null, ms: number) {
  const [seen, setSeen] = useState(id)
  useEffect(() => {
    if (id === seen) {
      return
    }
    const timer = setTimeout(() => setSeen(id), ms)
    return () => clearTimeout(timer)
  }, [id, seen, ms])
  return id !== null && id !== seen
}
