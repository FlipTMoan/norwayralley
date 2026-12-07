/*
 * Steering wheels through the Gamepad API (Rally.Vehicle.BrowserPad / WheelInput). Unity's Input System maps
 * standard pads (Xbox-type, the Xbox G923) itself; a wheel the browser does not map (the PlayStation/PC G923,
 * G29 ...) is read here. Pointers are made unsigned (>>> 0): the heap may pass 2 GB (tasks/lessons.md).
 */
mergeInto(LibraryManager.library, {
  /**
   * Fills out (floats, at most max): [index, standard 1/0, nAxes, nButtons, axes..., button values...] for the first
   * connected pad with axes; returns the floats written, 0 with no pad.
   */
  RallyPadRead: function (out, max) {
    out >>>= 0;
    var pads = navigator.getGamepads ? navigator.getGamepads() : [];
    for (var i = 0; i < pads.length; i++) {
      var p = pads[i];
      if (!p || p.connected === false || !p.axes || !p.axes.length) continue;
      var na = Math.min(p.axes.length, 16), nb = Math.min(p.buttons.length, 32);
      if (4 + na + nb > max) return 0;
      var base = out >>> 2;
      HEAPF32[base] = p.index; HEAPF32[base + 1] = p.mapping === 'standard' ? 1 : 0;
      HEAPF32[base + 2] = na; HEAPF32[base + 3] = nb;
      for (var a = 0; a < na; a++) HEAPF32[base + 4 + a] = p.axes[a];
      for (var b = 0; b < nb; b++) { var x = p.buttons[b]; HEAPF32[base + 4 + na + b] = typeof x === 'object' ? (x.pressed ? Math.max(1, x.value) : x.value) : x; }
      return 4 + na + nb;
    }
    return 0;
  },

  /** The id of the pad at index (navigator.getGamepads()[index].id), "" when gone. malloc'd UTF-8, freed by the marshaller. */
  RallyPadId: function (index) {
    var pads = navigator.getGamepads ? navigator.getGamepads() : [];
    var p = pads[index];
    var s = p && p.id ? p.id : '';
    var size = lengthBytesUTF8(s) + 1;
    var ptr = _malloc(size) >>> 0;
    stringToUTF8(s, ptr, size);
    return ptr;
  },
});
