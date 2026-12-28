<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/logo-dark.png">
    <img src="docs/images/logo-light.png" alt="mill55-control, open-source CNC mill control" width="300">
  </picture>
</p>

# Mill 55

A Windows app for running an EMCO Concept Mill 55 desktop CNC mill from a Windows 10 or 11 PC, through the mill's original electronics and network cable.

> **Beta. Not yet tried on a real mill.** It opens on Windows 10, but its tests have only run on Linux (under Mono), against a simulated mill. A CNC mill can injure you and break itself. Read [First try on the mill](docs/FIRST-TRY.md) before you connect, and keep a hand on the red emergency stop. The app is not a safety device.

This is an independent project. It is not made, approved or supported by EMCO. "EMCO", "Concept Mill" and "WinNC" belong to their owner and are used here only to say which machine the app is for.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/app-dark.png">
  <img src="docs/images/app-light.png" alt="The app after a program with two tools on the practice mill, with a 3D picture of the mill and the cut block">
</picture>

## What it does

- Homes the mill, moves each axis by hand and runs the spindle.
- Checks a G-code program and draws its path before anything moves.
- Shows the mill in 3D. The table, head and spindle follow the program, and the tool cuts the stock as it goes. Drag to turn the view, right-drag to move it, and use the wheel to zoom.
- Lets you set the size of the stock in the picture: a block or a tube, in X, Y and Z. It can also use an STL of the real part, with its holes.
- Tries the program on that stock first, and warns when a fast move would go through it or the program never touches it.
- Uses each tool's own size when the program gives it. Fusion and most other CAM programs write it as a comment.
- Works in millimetres or inches.
- Lets you type what a position is, which saves arithmetic when you find an edge with a tool or edge finder.
- Notices when your CAM program saves the open file again, and offers to load it.
- Has a light and a dark look. It starts with the one Windows uses.
- Runs programs, with Pause, Continue and Stop.
- Stops for tool changes, so you can change the tool by hand and set a new Z zero.
- Shows door, emergency stop and drive messages in plain words.
- Has a practice mill, so you can try everything without a machine.

## What it doesn't do yet

- The stock check doesn't know about your vise, clamps or tool holder, so it can't warn you about hitting them. The vise in the picture is only an example.
- Automatic tool changer, rotary axis, powered vise and coolant.
- Cutter compensation, subprograms, variables and work zeros other than G54. The app refuses programs that use them.

## What you need

- A Windows 10 or 11 PC with .NET Framework 4.8 (Windows 11 and current Windows 10 include it).
- A network port, or a USB network adapter.
- `Machine.zip` from EMCO's website, which holds the setup files the mill needs at every start. The app has a button that downloads it from EMCO. It is not included here.

## Install

1. Download the zip from the Releases tab and extract it.
2. Open `Mill55.exe`. It is unsigned, so Windows may warn about it.
3. Try the practice mill first.
4. Follow [First try on the mill](docs/FIRST-TRY.md).

## Supported G-code

G0, G1, G2/G3 (I J K or R), G4, G17/G18/G19, G20/G21, G54, G90/G91, drilling cycles G73, G81, G82 and G83 with G80, G98/G99, M0 to M6, M30, F, S and T.

Reference moves (G28, G30), tool length offsets (G43) and coolant commands are skipped, and the notes under the code say so. Anything else it can't run stops the program from starting, with the line and the reason.

## Using Fusion

`fusion/emco-concept-mill-55.cps` is a post processor for Autodesk Fusion. It writes only the G-code listed above, and stops with a reason if a toolpath needs anything else. It also writes the tool sizes and the stock size for the picture. [How to set it up](docs/FUSION.md).

## Build and test

You need the .NET SDK. The checks also need Mono and Python 3.

    dotnet build src -c Release
    sh tests/run.sh

This runs about 160 checks on the G-code reader, the practice mill, the stock and its warnings, the 3D picture and the network parts. The real-mill link had 74 more checks against a simulated mill. That simulator needs EMCO's own software, so it isn't included.

## More

- [Stock and tools in the picture](docs/STOCK.md)
- [How it works](docs/HOW-IT-WORKS.md)
- [Why this exists](docs/WHY.md)
- [Where the code came from](docs/ORIGINS.md)
- [Changes](CHANGELOG.md)

## Licence

[MIT](LICENSE). It covers this project's code only, not EMCO's software or files.
