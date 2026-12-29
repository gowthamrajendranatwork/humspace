import type { Language } from "@/lib/api"

/** `tag` tells browsers and screen readers how to show and speak a title. */
export const languages: Record<Language, { name: string; tag: string; hint: string }> = {
  tamil: { name: "Tamil", tag: "ta", hint: "Tamil or English letters" },
  english: { name: "English", tag: "en", hint: "" },
}

export const languageIds = Object.keys(languages) as Language[]
