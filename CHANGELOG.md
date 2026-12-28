# Changes

## 0.5.3-beta.1

- Reads the stock size that the Fusion post writes. Before this, a number ending in a point, such as `Z0.`, made the app skip that line and guess.

## 0.5.2-beta.1

- Draws very long programs about three times faster, so the picture stays smooth.
- Opening files and starting a program wait until the move to X0 Y0 has finished, so no other window can cover the Stop button.

## 0.5.1-beta.1

- Fixes the position display on Windows. The digits were spread too far apart, so the first digits of a long number could be cut off. The same measuring was in every version from 0.3.0 to 0.5.0. Don't use those versions on a mill.
- Fixes a few letters and a button that were slightly cut off on Windows.
- The checks now run on Windows as well, with every push.

## 0.5.0-beta.1

- Set the size of the stock in the picture, in X, Y and Z. It can be solid, a tube, or a shape from an STL file. The app remembers it for each program.
- Tries the program on the stock before you start, and warns about fast moves that go through it.
- Uses each tool's own size and tip when the program gives them.
- Millimetres or inches.
- Click a position to type what it is. "X0 Y0" raises the tool all the way and moves over the work zero.
- Offers to load the program again when it has been saved again. Recent programs, and dropping a file on the window.
- Shows the time left while a program runs, and the name of the tool to put in.
- Click a warning to see its line.
- The Fusion post processor is now included.
- The code that sends commands to the real mill hasn't changed.
- Still not tried on a real mill.

## 0.4.0-beta.1

- Redrawn to look like a machine's control panel. The position is on a dark display, the keys look like keys, and thin lines divide the window instead of rounded boxes.
- Bright colour is kept for Start, Stop, faults and the running line.
- Says why a program can't run before Start is pressed, and shows the line it is on while it runs.
- The connection page has its three steps on the left and the log on the right.
- Ctrl+O opens a program.
- The code that controls the real mill hasn't changed.
- Still not tried on a real mill. Version 0.3.0 has been opened on Windows 10.

## 0.3.0-beta.1

- New look, with a light and dark switch.
- 3D picture of the mill, which follows the program and cuts a block. It replaces the flat path view.
- Project logo in the app and as its icon.
- The window now sizes itself for Windows' display scaling.
- The code that controls the real mill hasn't changed.
- Still not tried on a real mill or on Windows.

## 0.2.0-beta.1

First published version. Earlier development was not kept in git, so the history starts here.

- Real-mill control over the network: home, move by hand, spindle, run, pause, stop, manual tool change.
- Practice mill, G-code check and path view.
- Not yet tried on a real mill or on Windows.
