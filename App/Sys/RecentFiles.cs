using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Shell;

namespace Novasnap.Sys
{
    /// <summary>タスクバーのアイコンの右クリックに、開いた画像の「最近使ったもの」を出さない</summary>
    public static class RecentFiles
    {
        public static void Hide(Application app)
        {
            try
            {
                // 「最近使ったもの」を含まない自前の一覧を出す（含まない一覧があると、Windows の自動の一覧は出ない）
                var list = new JumpList { ShowRecentCategory = false, ShowFrequentCategory = false };
                JumpList.SetJumpList(app, list);
                list.Apply();
            }
            catch (Exception e) { App.Log(e); }
            Clear();   // 前の版までにたまった分も消す
        }

        /// <summary>
        /// たまった「最近使ったもの」を消す。エクスプローラーから開いた画像は Windows が覚えるので、開くたびに呼ぶ
        /// </summary>
        public static void Clear()
        {
            try { ((IApplicationDestinations)new ApplicationDestinations()).RemoveAllDestinations(); }
            catch (Exception e) { App.Log(e); }
        }

        [ComImport, Guid("12337d35-94c6-48a0-bce7-6a9c69d4d600"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IApplicationDestinations
        {
            void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
            void RemoveDestination([MarshalAs(UnmanagedType.IUnknown)] object item);
            void RemoveAllDestinations();
        }

        [ComImport, Guid("86c14003-4d6b-4ef3-a7b4-0506663b2e68")]
        private class ApplicationDestinations { }
    }
}
