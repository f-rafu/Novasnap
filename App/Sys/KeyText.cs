namespace Novasnap.Sys
{
    public static class KeyText
    {
        /// <summary>画面に出すキーの名前（"Ctrl+Snapshot" → "Ctrl + PrtSc"）</summary>
        public static string Show(string spec) =>
            string.IsNullOrWhiteSpace(spec) ? Loc.T("keys.none")
                : spec.Replace("PrintScreen", "PrtSc").Replace("Snapshot", "PrtSc").Replace("Oem", "").Replace("+", " + ");
    }
}
