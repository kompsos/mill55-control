# Stock and tools in the picture

None of this changes how the mill moves. It is for the picture and for the warnings under the code.

## Setting the stock size

Type the size in the X, Y and Z boxes under the code. X is left to right, Y is front to back and Z is height. **More** has the rest:

- **Tube wall and work zero** makes it a tube along X, and sets where the work zero is on it.
- **Shape from an STL file** uses a model of the real part. Point the tool side of the model along Z.
- **Go by the program** forgets what you set.
- **Fresh piece** puts back what has been cut.

The app remembers the size for each recent program.

## Where it looks if you set nothing

1. An STL file beside the program with the same name, such as `plate.stl` beside `plate.nc`.
2. A stock line in the program, in the program's own units. The low corner comes first, measured from the work zero:

       (STOCK X-50 Y-25 Z-20 X50 Y25 Z0)

3. Otherwise it guesses a block a little bigger than the cuts.

If the program has a stock line, an STL is moved onto it, so it doesn't matter where the model's own origin is. An STL that is a different size is ignored.

## Tool sizes

The app reads comments such as `(T1 1/4 in flat end mill D6.35)` or `(T1 D=0.25 - ball end mill)`. The words ball, drill, spot and chamfer set the shape of the tip. If the program gives no sizes, set one for the whole program under the stock boxes.

## Warnings

| Warning | What it means |
|---|---|
| A fast move goes through the stock | A G0 move passes more than 0.2 mm deep through material that is still there |
| The program never touches the stock | The work zero in the CAM setup probably isn't where you think |
| The tool goes below the stock | Normal for a cut right through. Leave open space under it |

It doesn't know your vise, clamps or tool holder. No warning doesn't mean it is safe.
