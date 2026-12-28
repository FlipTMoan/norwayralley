/*
 * The graphics chip's own timer (Gameplay/GpuTimer.cs): EXT_disjoint_timer_query_webgl2, one query round a picture, asked for its answer in later pictures and never waited for.
 * An answer the driver calls broken (GPU_DISJOINT_EXT: the clock was changed meanwhile) is thrown away.
 */
mergeInto(LibraryManager.library, {
  $RallyGpu: { ext: null, open: null, asked: [], free: [] },

  /** 1: the browser offers it, 0: it does not. */
  RallyGpuTimer__deps: ['$RallyGpu'],
  RallyGpuTimer: function () {
    var gl = typeof GLctx !== 'undefined' ? GLctx : null;
    if (!gl || !gl.createQuery) return 0;
    RallyGpu.ext = gl.getExtension('EXT_disjoint_timer_query_webgl2');
    return RallyGpu.ext && gl.getQuery(RallyGpu.ext.TIME_ELAPSED_EXT, RallyGpu.ext.QUERY_COUNTER_BITS_EXT) > 0 ? 1 : 0;
  },

  RallyGpuBegin__deps: ['$RallyGpu'],
  RallyGpuBegin: function () {
    var g = RallyGpu, gl = GLctx;
    if (!g.ext || g.open || g.asked.length >= 8 || gl.isContextLost()) return;
    g.open = g.free.pop() || gl.createQuery();
    gl.beginQuery(g.ext.TIME_ELAPSED_EXT, g.open);
  },

  RallyGpuEnd__deps: ['$RallyGpu'],
  RallyGpuEnd: function () {
    var g = RallyGpu;
    if (!g.open) return;
    GLctx.endQuery(g.ext.TIME_ELAPSED_EXT);
    g.asked.push(g.open); g.open = null;
  },

  /** Seconds since the page was opened. */
  RallyPageSeconds: function () { return performance.now() / 1000; },

  /** The oldest answer that is there, ms; -1: none. */
  RallyGpuTake__deps: ['$RallyGpu'],
  RallyGpuTake: function () {
    var g = RallyGpu, gl = GLctx;
    while (g.asked.length && gl.getQueryParameter(g.asked[0], gl.QUERY_RESULT_AVAILABLE)) {
      var q = g.asked.shift(), ns = gl.getQueryParameter(q, gl.QUERY_RESULT);
      g.free.push(q);
      if (!gl.getParameter(g.ext.GPU_DISJOINT_EXT)) return ns / 1e6;
    }
    return -1;
  },
});
