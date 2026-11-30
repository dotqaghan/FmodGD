<img src="https://www.fmod.com/assets/fmod-logo.svg" alt="FMOD logo" width="150">

# FmodGD

This addon aims to provide a feature-rich integration for FMOD in Godot 4 purely as a C# addon for both the ability to use it from other C# code and for ease of modifiability by the game dev.

Initially separated from a game project I had, the scope of this project have gotten quite big for me to maintain, and I've gotten really bored with developing it, so I chose to release it as a somewhat half-baked addon. However I believe it is structurally clean enough that anyone could pick it up and continue from it, so it could work as a reference. Contributions are nevertheless welcome

> [!WARNING]
>
> This project is not affiliated with or endorsed by Firelight Technologies Pty, Ltd. To use FMOD in your application,
> you are required to include attribution by Firelight Technologies' terms.
> Commercial use of FMOD products may require a license from FMOD. Refer to [here][FMOD licensing] for more information.

## Why

Wanted to use FMOD for a game project, however [GDExtension by utopia-rise](https://github.com/utopia-rise/fmod-gdextension)
lacked C# bindings. I also thought writing a simple addon instead of a GDExtension could have been a good idea.

## Installation and Usage

Refer to the [wiki][Wiki] for instructions.

## Features

* A Project Explorer ![Studio project explorer](addons/FmodGD/screenshots/project-explorer.png)

* Picker dialogs for events and parameters for ease of use ![Event picker](addons/FmodGD/screenshots/event-picker.png)

* Included support for localization

* C# integration

## Supported Platforms

| Platform               | Support | Notes                      |
|------------------------|---------|----------------------------|
| Linux                  | Yes     |                            |
| Mac                    | Maybe   | Not tested                 |
| Windows                | Yes     |                            |
| Android                | Yes     |                            |
| iOS                    | Maybe   | Not tested                 |
| HTML5                  | No      |                            |

Tested with FMOD 2.03.14 and 2.04.00 and Godot 4.7.2

## Notes

Although the core of the project was initially handwritten other than the python generation script, after the scope
of the project expanded to what it is currently, AI assistance was used in development, especially in the area of
supporting macOS and iOS which I have no device to test.


[Wiki]: https://github.com/dotqaghan/FmodGD/wiki

[FMOD licensing]: https://www.fmod.com/licensing
[FMOD attribution]: https://fmod.com/attribution

