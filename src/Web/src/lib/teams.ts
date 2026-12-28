import type { Team } from "@/lib/api"

/** Always the name with the color, for people who do not see red and blue well. */
export const teams = {
  red: { name: "Red", className: "bg-team-red text-white" },
  blue: { name: "Blue", className: "bg-team-blue text-white" },
} satisfies Record<Team, { name: string; className: string }>

export const teamIds: Team[] = ["red", "blue"]

export const isTeam = (value: string | undefined): value is Team => value === "red" || value === "blue"
