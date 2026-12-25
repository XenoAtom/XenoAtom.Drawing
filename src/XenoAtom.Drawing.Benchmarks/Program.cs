using XenoAtom.Drawing.Benchmarks.Layouts;

if (args is ["layouts", .. var rest])
{
    LayoutStudy.Run(rest);
}
