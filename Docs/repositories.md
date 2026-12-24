# The engine's repositories, and a game's

The engine is in two repositories, as a game built on it is: a private one, where it is worked on, and a public one, its
front.

## Private and public

- **The private repository** has every commit. Work is done there.
- **The public repository** has one commit for each version tag pushed to the private one, on the public branch named as
  the branch the tag is on, and the same tag with its message. `.github/workflows/public-sync.yml` makes it, with
  `tools/public-sync.py`, on every pushed `v*` tag. Nothing else is published.
- A tag is a full version (`vX.Y.Z`) or an unstable build of one (`vX.Y.Z-unstable.N`), with its release notes as its
  message.

## How a game takes the engine

A game's repository holds the engine as a Git submodule, in a folder named `Engine`. Its Godot projects name
`Engine/Godot` as their resource folder `engine`, import `Engine/Godot/GodotProject.props`, and take their packages
from `Engine/packages`.

- **A game's private repository builds on the engine's private one.** Its submodule names the private address and, on
  its main and its release branches, a release of the engine: a commit that carries a version tag. The game's push hook
  refuses any other there. A branch of work may name any commit, so that work on both is done together.
- **A game's public repository builds on the engine's public one.** A public commit of the game names the public
  address and a public commit of the engine's.

The two are never the same commit, since a public commit is made by the sync, so neither side's reference is copied to
the other. A game's own sync changes it over. Every public commit of the engine's says in its message which private
commit it is of (`Of <commit>`): the game's sync finds the public tag whose commit is of the one the game names, and
writes that public commit in its place, with the public address. It reads the engine's public repository alone, so a
game's sync holds no key to the engine's private one. So:

- A game is released only on a commit of the engine's that carries a version tag, and whose tag is public.
- A game's sync that finds no such tag fails, and publishes nothing. Nothing public is left naming a commit it cannot
  fetch.
- Between a game's releases its main names a release of the engine too, a full version or an unstable build.

## Order of a release

1. The engine's work is merged, and the engine is tagged. Its sync publishes the tag.
2. The game moves its submodule to that tag's commit.
3. The game is tagged. Its sync publishes it, naming the engine's public commit of the tag.
