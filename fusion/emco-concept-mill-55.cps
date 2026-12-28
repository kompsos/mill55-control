/**
  EMCO Concept Mill 55 post processor for Autodesk Fusion.
  Written for the mill55-control app: https://github.com/kompsos/mill55-control

  It only uses the G-code that the app can run. Anything the app can't run stops here with a reason,
  so a bad file never reaches the mill.

  MIT License. Not made, approved or supported by EMCO or Autodesk.
*/
description = "EMCO Concept Mill 55 (mill55-control)";
vendor = "EMCO";
vendorUrl = "https://github.com/kompsos/mill55-control";
legal = "MIT License";
certificationLevel = 2;
minimumRevision = 45702;
longDescription = "Three-axis milling for the EMCO Concept Mill 55, run by the mill55-control app. Fanuc-style G-code.";

extension = "nc";
setCodePage("ascii");
capabilities = CAPABILITY_MILLING;
tolerance = spatial(0.002, MM);
minimumChordLength = spatial(0.25, MM);
minimumCircularRadius = spatial(0.05, MM);
maximumCircularRadius = spatial(500, MM);
minimumCircularSweep = toRad(0.5);
maximumCircularSweep = toRad(180);
allowHelicalMoves = true;
allowedCircularPlanes = 1 << PLANE_XY;       // arcs in other planes become short straight moves

var MIN_RPM = 150, MAX_RPM = 3500;           // spindle limits of the mill
var MAX_FEED = 2000;                         // mm/min, highest working feed on the data sheet

properties = {
  showNotes: {
    title: "Write notes", description: "Writes the tools, the stock size and the operation names as comments.",
    group: "formats", type: "boolean", value: true, scope: "post"
  },
  useSpaces: {
    title: "Spaces between words", description: "Makes the file easier to read.",
    group: "formats", type: "boolean", value: true, scope: "post"
  }
};

var gFormat = createFormat({prefix: "G", decimals: 0});
var mFormat = createFormat({prefix: "M", decimals: 0});
var xyzFormat = createFormat({decimals: 3, forceDecimal: true});
var inchFormat = createFormat({decimals: 4, forceDecimal: true});
var feedFormat = createFormat({decimals: 1});
var rpmFormat = createFormat({decimals: 0});
var secFormat = createFormat({decimals: 2, forceDecimal: true});

var xOutput, yOutput, zOutput, iOutput, jOutput, feedOutput;
var gMotion = createModal({force: false}, gFormat);
var gCycle = createModal({force: false}, gFormat);
var lengthFormat;
var currentTool = -1;

function writeComment(text) {
  // Brackets inside a comment would end it early.
  writeln("(" + String(text).replace(/[()]/g, " ").replace(/[^\x20-\x7e]/g, "?") + ")");
}

function resetMotion() {
  xOutput.reset(); yOutput.reset(); zOutput.reset(); feedOutput.reset(); gMotion.reset();
}

function onOpen() {
  setWordSeparator(getProperty("useSpaces") ? " " : "");
  lengthFormat = unit == MM ? xyzFormat : inchFormat;
  xOutput = createVariable({prefix: "X"}, lengthFormat);
  yOutput = createVariable({prefix: "Y"}, lengthFormat);
  zOutput = createVariable({prefix: "Z"}, lengthFormat);
  iOutput = createReferenceVariable({prefix: "I", force: true}, lengthFormat);
  jOutput = createReferenceVariable({prefix: "J", force: true}, lengthFormat);
  feedOutput = createVariable({prefix: "F"}, feedFormat);

  if (programName) {
    writeComment(programName);
  }
  writeComment("EMCO Concept Mill 55, mill55-control");
  if (getProperty("showNotes")) {
    var tools = getToolTable();
    for (var i = 0; i < tools.getNumberOfTools(); ++i) {
      var t = tools.getTool(i);
      // The app reads the size and the kind of tool from this line, for its picture and its warnings.
      var kind = getToolTypeName(t.type), about = t.description || "";
      if (about.toLowerCase().indexOf(kind.toLowerCase()) < 0) {
        about = about ? about + ", " + kind : kind;
      }
      writeComment("T" + t.number + " " + about + " D" + lengthFormat.format(t.diameter));
    }
    // The size and place of the stock box in the setup, also for the picture.
    var stock = getWorkpiece();
    if (stock && stock.upper.x > stock.lower.x && stock.upper.y > stock.lower.y && stock.upper.z > stock.lower.z) {
      writeComment("STOCK X" + lengthFormat.format(stock.lower.x) + " Y" + lengthFormat.format(stock.lower.y) + " Z" + lengthFormat.format(stock.lower.z) +
        " X" + lengthFormat.format(stock.upper.x) + " Y" + lengthFormat.format(stock.upper.y) + " Z" + lengthFormat.format(stock.upper.z));
    }
  }
  writeBlock(gFormat.format(unit == MM ? 21 : 20), gFormat.format(90), gFormat.format(17));
  writeBlock(gFormat.format(54));
}

function onSection() {
  if (currentSection.getType() != TYPE_MILLING) {
    error("The Mill 55 post only does milling.");
    return;
  }
  if (currentSection.isMultiAxis() || !isSameDirection(currentSection.workPlane.forward, new Vector(0, 0, 1))) {
    error("The Mill 55 has three axes. Turn the part over in a second setup instead of tilting the tool.");
    return;
  }
  if (currentSection.workOffset > 1) {
    error("Only work offset 1 (G54) works in the Mill 55 app. Set WCS offset to 1 in the setup's Post Process tab.");
    return;
  }
  setTranslation(currentSection.workOrigin);
  setRotation(currentSection.workPlane);

  var rpm = Math.round(spindleSpeed);
  if (rpm < MIN_RPM || rpm > MAX_RPM) {
    error("Spindle speed " + rpm + " rpm is outside this mill's " + MIN_RPM + " to " + MAX_RPM + " rpm.");
    return;
  }

  var start = getFramePosition(currentSection.getInitialPosition());
  var change = currentTool != tool.number;
  if (!isFirstSection()) {
    // Every operation ends at its clearance height, so moving sideways from here is safe.
    writeBlock(gMotion.format(0), zOutput.format(start.z > getCurrentPosition().z ? start.z : getCurrentPosition().z));
  }
  if (getProperty("showNotes") && hasParameter("operation-comment")) {
    writeComment(getParameter("operation-comment"));
  }
  if (change) {
    if (!isFirstSection()) {
      writeBlock(mFormat.format(5));
    }
    writeBlock("T" + tool.number, mFormat.format(6));
    currentTool = tool.number;
  }
  if (change || isSpindleSpeedDifferent()) {
    writeBlock("S" + rpmFormat.format(rpm), mFormat.format(tool.clockwise ? 3 : 4));
  }
  resetMotion();
  // Up first, then across. The operation comes down by itself.
  writeBlock(gMotion.format(0), zOutput.format(start.z));
  writeBlock(gMotion.format(0), xOutput.format(start.x), yOutput.format(start.y));
}

function onDwell(seconds) {
  // The app reads X in seconds.
  writeBlock(gFormat.format(4), "X" + secFormat.format(seconds));
}

function onSpindleSpeed(rpm) {
  if (rpm < MIN_RPM || rpm > MAX_RPM) {
    error("Spindle speed " + rpm + " rpm is outside this mill's range.");
  }
  writeBlock("S" + rpmFormat.format(rpm));
}

function onRadiusCompensation() {
  if (radiusCompensation != RADIUS_COMPENSATION_OFF) {
    error("The Mill 55 app can't do cutter compensation. Set Compensation Type to In computer.");
  }
}

function getFeed(f) {
  var limit = unit == MM ? MAX_FEED : MAX_FEED / 25.4;
  return feedOutput.format(Math.min(f, limit));
}

function onRapid(_x, _y, _z) {
  var x = xOutput.format(_x), y = yOutput.format(_y), z = zOutput.format(_z);
  if (x || y || z) {
    writeBlock(gMotion.format(0), x, y, z);
    feedOutput.reset();
  }
}

function onLinear(_x, _y, _z, feed) {
  var x = xOutput.format(_x), y = yOutput.format(_y), z = zOutput.format(_z);
  if (x || y || z) {
    writeBlock(gMotion.format(1), x, y, z, getFeed(feed));
  }
}

function onRapid5D() { error("Five-axis moves don't work on this mill."); }
function onLinear5D() { error("Five-axis moves don't work on this mill."); }

function onCircular(clockwise, cx, cy, cz, x, y, z, feed) {
  if (getCircularPlane() != PLANE_XY) {
    linearize(tolerance);
    return;
  }
  var start = getCurrentPosition();
  xOutput.reset(); yOutput.reset();
  // G2 and G3 are always written in full.
  gMotion.reset();
  writeBlock(gMotion.format(clockwise ? 2 : 3), xOutput.format(x), yOutput.format(y), zOutput.format(z),
    iOutput.format(cx - start.x, 0), jOutput.format(cy - start.y, 0), getFeed(feed));
}

function onCycle() {}

function onCyclePoint(x, y, z) {
  if (!isFirstCyclePoint()) {
    var px = xOutput.format(x), py = yOutput.format(y);
    if (px || py) {
      writeBlock(px, py);
    }
    return;
  }
  var code, extra = [];
  switch (cycleType) {
  case "drilling":
    code = 81;
    break;
  case "counter-boring":
    code = cycle.dwell > 0 ? 82 : 81;
    if (cycle.dwell > 0) {
      extra.push("P" + Math.round(cycle.dwell * 1000));
    }
    break;
  case "chip-breaking":
    code = 73;
    extra.push("Q" + lengthFormat.format(cycle.incrementalDepth));
    break;
  case "deep-drilling":
    code = 83;
    extra.push("Q" + lengthFormat.format(cycle.incrementalDepth));
    break;
  default:
    expandCyclePoint(x, y, z);
    return;
  }
  resetMotion();
  writeBlock(gMotion.format(0), zOutput.format(cycle.clearance));
  zOutput.reset();
  writeBlock(gFormat.format(98), gFormat.format(code), xOutput.format(x), yOutput.format(y), zOutput.format(z),
    "R" + lengthFormat.format(cycle.retract), extra.join(getWordSeparator()), getFeed(cycle.feedrate));
}

function onCycleEnd() {
  if (!cycleExpanded) {
    writeBlock(gFormat.format(80));
    resetMotion();
  }
}

function onCommand(command) {
  switch (command) {
  case COMMAND_STOP:
    writeBlock(mFormat.format(0));
    return;
  case COMMAND_OPTIONAL_STOP:
    writeBlock(mFormat.format(1));
    return;
  case COMMAND_START_SPINDLE:
    writeBlock("S" + rpmFormat.format(spindleSpeed), mFormat.format(tool.clockwise ? 3 : 4));
    return;
  case COMMAND_STOP_SPINDLE:
    writeBlock(mFormat.format(5));
    return;
  case COMMAND_COOLANT_ON:
  case COMMAND_COOLANT_OFF:
  case COMMAND_LOCK_MULTI_AXIS:
  case COMMAND_UNLOCK_MULTI_AXIS:
  case COMMAND_BREAK_CONTROL:
  case COMMAND_TOOL_MEASURE:
    return;                                  // nothing on this mill to do it with
  }
  onUnsupportedCommand(command);
}

function onSectionEnd() {
  resetMotion();
}

function onClose() {
  writeBlock(mFormat.format(5));
  writeBlock(mFormat.format(30));
}

function writeBlock() {
  writeWords(arguments);
}
