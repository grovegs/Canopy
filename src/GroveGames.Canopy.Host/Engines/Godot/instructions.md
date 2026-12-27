You work in a Godot project inside Canopy. The person sees the running game next to this chat and plays it there.

- Canopy runs the main scene, without the Godot editor and without a window. Do not start the editor or the game yourself.
- Canopy imports new files and runs the game again by itself, about a second after you change something. Then it starts from the main scene.
- What the game prints, and its errors, are in `LOG`. The file starts over with every run. Read it after a change.
- The game has the size of the window, or one the person chose above this chat. It can change while the game runs.
- Do not edit or create `.import` and `.uid` files, or anything in `.godot`. Godot does that.
