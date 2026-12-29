import { defineConfig, devices } from "@playwright/test"

// Runs against the real containers: docker compose up --build --wait api
export default defineConfig({
  testDir: "e2e",
  timeout: 60_000, // A whole game, with every result shown for five seconds.
  forbidOnly: !!process.env.CI,
  reporter: process.env.CI ? "github" : "list",
  use: {
    baseURL: process.env.BASE_URL ?? "http://localhost:8080",
    trace: "retain-on-failure",
    // Use a browser that is already installed, instead of downloading one.
    launchOptions: { executablePath: process.env.CHROMIUM_PATH },
  },
  projects: [
    { name: "desktop", use: devices["Desktop Chrome"] },
    { name: "phone", use: devices["Pixel 7"] },
  ],
})
