# Canopy for Unity

Shows the running game in [Canopy](https://github.com/grovegs/Canopy) and takes mouse and keyboard input from it.

Install the package from this git URL, with the version of your Canopy at the end, and open the project in a Canopy tab:

```text
https://github.com/grovegs/Canopy.git#upm/v0.6.0-dev
```

There is nothing to set up, and nothing changes in the game while Canopy is closed. The package works only in the Editor and adds nothing to builds.

Canopy opens the Editor with `-canopyHidden`, and in batch mode on Windows and Linux, which keeps it out of sight. An Editor you open yourself stays visible.

Requires Unity 6 or later on macOS, Windows or Linux, and the Input System package. On Windows and Linux the graphics card needs compute shaders, which nearly all have.
