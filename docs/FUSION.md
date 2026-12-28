# Setting up Fusion

1. In Fusion, open the Manufacture workspace, then **Manage > Post Library**.
2. Import `fusion/emco-concept-mill-55.cps` into your local or cloud library.
3. In your setup, set the work offset (WCS offset) to 1 or leave it at 0.
4. When you post-process, pick "EMCO Concept Mill 55 (mill55-control)". It makes an `.nc` file for the app.

The post stops with a message if the spindle speed is outside 150 to 3500 rpm, the tool is tilted, or cutter compensation is set to anything but "In computer".

## Showing the real part in the app

The post writes the size of the setup's stock box. To see the real shape too, such as a tube with holes, save the stock body as an STL with the same name in the same folder as the program. Its axes must point the same way as the setup's.
