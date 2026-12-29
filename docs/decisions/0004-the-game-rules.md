# 4. The rules of the game

**Decided:** one class, `Play`, holds the rules in memory and knows nothing about HTTP or the database. A request locks the room's row, loads the game, applies one move and saves. `GameView` alone decides who may see the movie.

- **Rules apart from storage.** A two-minute turn is tested in a millisecond, because time is just a value that the test passes in. The tests with a real database are left with what only they can show: taps at the same moment.
- **The server owns the clock, but runs no timer.** The turn stores the time used and since when the clock has been running. The first request after the end records "time is up", as of the moment it was. A restart or a second copy of the API changes nothing.
- **Moves name their turn and movie.** A second "Got it", or one that arrives late, fits nothing and changes nothing. The phone gets the current state as a normal answer, so it never has to handle a race.
- **One lock per room, not a rule per table.** Every move touches several rows: the movie, the turn, the next turn, the score. Taking turns on one row is easier to trust than separate conditions on each. One room makes a few changes a minute, so nobody waits.
- **The score is added up, not stored.** It cannot disagree with the results.
- **A guessed title stays off the TV until the next actor starts.** Until then the host can undo a mistake, and a replay with a known title is no game.
- **Rapid fire is one turn with many movies.** A decided movie brings the next one in the same request, so no phone has to ask for it. The host takes back a single point there, not the turn, because the clock has moved on. The buttons on the phones wait 1.5 seconds after a new movie, so a second tap does not score it.
- **A queue must not give hints.** The guessers may have queued the same movie that is being acted. It stays in their list until it is decided, and adding it is not refused, or the app would confirm a guess. Before a game, players see only what they added themselves, because they can still change team.
- **One language in a game.** The host chooses it between games. Queued movies remember their language, so they wait when it changes.
- **The next actor is drawn a turn early.** The TV announces them so they can get ready, so the draw between players who acted equally often always gives the same person for the same turn.
- **A typed movie is a row in the same table, marked as not on the list.** Everything else then works the same, and the row counts how many rooms wanted it. The owner can pick good ones later.
- **Games stay when a room is deleted.** They lose the link to the room and the players, so no names are left. They show what a host used, and how hard each movie is.
- **The movie list is a file in the code.** A change is reviewed, released and rolled back like any other. When the owner can edit it on a page, it moves to the database only.

**What would change our minds:** games with much faster moves than one every few seconds. Then the room would live in the memory of one server, with the database as its backup.
