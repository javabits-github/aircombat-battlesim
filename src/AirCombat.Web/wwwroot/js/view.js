// AirCombat web viewer - small DOM helpers for the map's zoom/pan.
// These convert between the browser's client (viewport) pixel coordinates and the SVG's
// viewBox user space, so a mouse drag pans by the right amount regardless of the window
// size. getScreenCTM() folds in the viewBox transform and the element's on-page position,
// so the conversion is exact (including the xMidYMid letterboxing).
//
// These are a thin browser-only DOM bridge (getScreenCTM / createSVGPoint / matrixTransform)
// and are not unit-testable in the xunit suite (there is no DOM there). The zoom/pan *math*
// that consumes their output lives in MapView (C#, unit-tested in MapViewTests); the C# side
// that calls these (BattleViewer.ToSvgPoint / GetSvgScale) is a thin JS-interop passthrough.

// Convert a client (viewport) point to the SVG's viewBox user space. Returns [x, y].
window.acToSvgPoint = function (svg, clientX, clientY) {
    const ctm = svg.getScreenCTM();
    if (!ctm) return [clientX, clientY];
    const pt = svg.createSVGPoint();
    pt.x = clientX;
    pt.y = clientY;
    const p = pt.matrixTransform(ctm.inverse());
    return [p.x, p.y];
};

// The viewBox-units-per-client-pixel scale (the uniform "meet" scale). Used to turn a mouse
// drag delta (client px) into a pan offset (viewBox units).
window.acSvgScale = function (svg) {
    const ctm = svg.getScreenCTM();
    return ctm ? 1 / ctm.a : 1;
};

// Trigger a browser download of a text payload (K2 - the scenario editor's "Export JSON":
// a Blob + a synthetic anchor click, the standard static-host download; no server needed,
// which is what GitHub Pages requires).
window.acDownloadText = function (filename, text, mime) {
    const blob = new Blob([text], { type: mime || "application/json" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 0);
};
