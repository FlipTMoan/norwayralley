/*
 * Can the browser's graphics device blend (filter) 32-bit float textures? Not all phones can (Core/GpuCaps.BlendsFloat). The browser is asked for
 * the ability itself, on the device the game draws with: 1 = granted, 0 = not there, -1 = could not be found out.
 */
mergeInto(LibraryManager.library, {
  RallyFloatBlend: function () {
    try {
      if (typeof GLctx !== 'undefined' && GLctx) return GLctx.getExtension('OES_texture_float_linear') ? 1 : 0;
      if (typeof wgpu !== 'undefined' && typeof GPUDevice !== 'undefined')
        for (var k in wgpu) if (wgpu[k] instanceof GPUDevice) return wgpu[k].features.has('float32-filterable') ? 1 : 0;
    } catch (e) { }
    return -1;
  },
});
