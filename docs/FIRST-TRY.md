# First try on the mill

This app has only run against EMCO's controller program in a simulation. It has never touched a real Concept Mill 55. Go in this order, and stop at the first thing that looks wrong.

**The red emergency stop on the mill is your safety, not the screen.** If the network cable comes out or the PC freezes during a move, the mill can finish that move and a few more that it already received.

## Before you start
- Plug the mill's network cable into the PC. If the PC has no spare network port, use a USB network adapter.
- Take the tool out of the spindle, empty the vise and shut the door.
- Look at the spindle drive in the electrical cabinet, with the power off. Note whether it says Lenze or Felderer.
- Try the emergency stop. It must cut the drives with no PC connected.

## Connect
1. Open Mill55.exe and go to "Connect to the mill".
2. In step 1, pick the network port and press "Set address for the mill".
3. In step 2, press "Download from EMCO". This needs internet once.
4. Switch the mill on and wait two minutes.
5. In step 3, pick the machine version and spindle drive, then press "Connect to the real mill".

If it doesn't connect, press "Open the log folder" and send the newest file.

## First moves, with a hand on the emergency stop
1. Leave "Careful" ticked.
2. Press Home. Z must go **up** first. Then X and Y move. If any axis goes the wrong way or keeps pushing at the end, hit the emergency stop.
3. Set the step to 1 mm and press each arrow once. Check the direction, and measure one 10 mm move on each axis.
4. Move slowly toward each end of travel in small steps. This mill's own calibration was lost with the old PC, so the end limits may be off by some millimetres. Stop before anything touches.
5. Move away from the work zero and press "X0 Y0". Z must go all the way up before X and then Y move.
6. Turn the spindle on at 500 rpm. It must turn clockwise seen from above. Turn it off.
7. While the spindle turns, press "Stop / reset". Then test the emergency stop the same way. After an emergency stop you have to home again.
8. Run a short program in the air, well above the vise. Only then cut something soft.

## Not covered yet
- Automatic tool changer: the app stops and asks you to change the tool by hand. The tool changer versions in the list have not been tested, even in simulation.
- Rotary axis, powered vise and coolant.
