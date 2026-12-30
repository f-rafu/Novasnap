namespace Novasnap
{
    /// <summary>落とした画像を、位置で「編集」と「参考表示」に分ける</summary>
    public static class DropZones
    {
        /// <summary>
        /// 落とした位置が参考表示の側なら true。split は lr（左右）/ tb（上下）、first は左（上）の側（edit / pin）、
        /// ratio は左（上）の側の広さ（%）
        /// </summary>
        public static bool IsPin(double x, double y, double width, double height, string split, string first, int ratio)
        {
            double size = split == "tb" ? height : width;
            double at = split == "tb" ? y : x;
            bool inFirst = size > 0 && at < size * ratio / 100.0;
            return inFirst == (first == "pin");
        }
    }
}
