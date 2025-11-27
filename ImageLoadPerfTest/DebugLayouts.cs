using Microsoft.Maui.Layouts;
using System.Diagnostics;

namespace ImageLoadPerfTest;

//------------------------------------------------------------
// Debug AbsoluteLayout
//------------------------------------------------------------

public class DebugAbsolute : AbsoluteLayout {
    public string Name { get; set; }

    public DebugAbsolute(string name) {
        Name = name;
    }

    protected override ILayoutManager CreateLayoutManager() {
        return new DebugAbsManager(this);
    }
}

public class DebugAbsManager : AbsoluteLayoutManager {
    private readonly DebugAbsolute _layout;

    public DebugAbsManager(DebugAbsolute layout) : base(layout) {
        _layout = layout;
    }

    public override Size Measure(double widthConstraint, double heightConstraint) {
        Debug.WriteLine($"[MEASURE ABS] {_layout.Name}  w={widthConstraint}  h={heightConstraint}");
        return base.Measure(widthConstraint, heightConstraint);
    }

    public override Size ArrangeChildren(Rect bounds) {
        Debug.WriteLine($"[ARRANGE ABS] {_layout.Name}  {bounds}");
        return base.ArrangeChildren(bounds);
    }
}

// ------------------------------------------------------------
// Debug Grid
// ------------------------------------------------------------

public class DebugGrid : Grid {
    public string Name { get; set; }

    public DebugGrid(string name) {
        Name = name;
    }

    protected override ILayoutManager CreateLayoutManager() {
        return new DebugGridManager(this);
    }
}

public class DebugGridManager : GridLayoutManager {
    private readonly DebugGrid _layout;

    public DebugGridManager(DebugGrid layout) : base(layout) {
        _layout = layout;
    }

    public override Size Measure(double widthConstraint, double heightConstraint) {
        Debug.WriteLine($"[MEASURE GRID] {_layout.Name}  w={widthConstraint}  h={heightConstraint}");
        return base.Measure(widthConstraint, heightConstraint);
    }

    public override Size ArrangeChildren(Rect bounds) {
        Debug.WriteLine($"[ARRANGE GRID] {_layout.Name}  {bounds}");
        return base.ArrangeChildren(bounds);
    }
}
