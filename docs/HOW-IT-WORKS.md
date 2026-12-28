# How it works

## The parts

    G-code file -> program reader -> list of steps -> mill link -> network -> mill's controller -> motors

The mill has its own computer inside, the controller. It times the motor steps and watches the door, the emergency stop and the ends of travel. The PC doesn't drive the motors. It sends the controller moves and reads back what happens.

| File | Job |
|---|---|
| `src/Gcode.cs` | Reads G-code and turns it into steps. Splits arcs into short lines within 0.01 mm |
| `src/Mill.cs` | `IMill`, the list of things any mill must do, and the practice mill |
| `src/RealMill.cs` | The network link to the real controller |
| `src/Net.cs` | Finds the network port and sets its address. Can also listen and record |
| `src/Capture.cs` | Reads network recordings, for finding faults |
| `src/MillView.cs` | The 3D picture: the mill's parts, the mouse, and following the mill |
| `src/Stock.cs` | The stock that gets cut in the picture: a block, a tube or a shape from an STL file |
| `src/StockSize.cs` | The stock size typed in the app |
| `src/StockCheck.cs` | Runs the program on the stock ahead of time and lists what looks wrong |
| `src/Notes.cs` | Reads tool and stock sizes from the program's comments |
| `src/Render3D.cs` | Draws 3D shapes without any graphics library |
| `src/Theme.cs` | Light and dark colours, and the buttons and switches |
| `src/Units.cs`, `src/Settings.cs` | Millimetres or inches, and the choices the app remembers |
| `src/Dialogs.cs` | The two small windows that ask for a position and a stock size |
| `src/MainForm.cs` | The main window |

The screen only talks to `IMill`, so the practice mill and the real mill use the same buttons.

## Connecting

1. The PC opens a TCP connection to the controller.
2. The controller asks for its setup files. The app sends the ones from EMCO's `Machine.zip`, plus a short options file with the machine version and spindle drive.
3. The controller reports its travel limits. From then on, both sides exchange short messages.

## Running a program

- The app checks that the whole program fits in the travel before it starts.
- It sends moves a little ahead, about two seconds' worth, so the mill never waits. A single long move can last longer than that.
- It splits the program at each tool change or programmed pause. The controller is idle in between, so the door can be opened.
- After a tool change it goes back up first, then across, then down.

## The 3D picture

- The picture gets its position from the same `IMill` as the numbers on the screen. It works nothing out for itself, so it can't disagree with them.
- As on the real mill, the table moves in X and Y and the head moves in Z.
- The stock is a grid of columns, and each column can have gaps, so a tube can be hollow and a hole can go through one wall. Each stretch of movement takes away what the tool passes through, so fast playback cuts the same shape as real time.
- On the real mill, the picture joins up the positions the controller reports, so small details can be cut slightly short in the picture. The mill itself isn't affected.
- The mill's shape was drawn for this app from published sizes and by eye from photos. It isn't an exact copy.

## When something goes wrong

- **Door or emergency stop:** the controller stops the mill, and the app shows why. After an emergency stop you have to home again.
- **App closed:** in the simulation the axes stopped within about a second.
- **Cable pulled or PC frozen:** the controller isn't told, so the mill can finish the moves it already has. Use the emergency stop.
- Every connection is written to a log in `%LOCALAPPDATA%\Mill55\logs`.
