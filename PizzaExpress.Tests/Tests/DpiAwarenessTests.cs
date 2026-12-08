using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>
    /// v2.82: the app is System DPI aware (crisp text on a scaled display) and Form1 scales
    /// linearly with the DPI, so the 125%/150% layout simulated in LayoutFitTests is what runs.
    /// </summary>
    [TestClass]
    public class DpiAwarenessTests
    {
        private const string WindowsSettings2005 = "http://schemas.microsoft.com/SMI/2005/WindowsSettings";
        private const string WindowsSettings2016 = "http://schemas.microsoft.com/SMI/2016/WindowsSettings";

        [TestMethod]
        public void Executable_DeclaresSystemDpiAwarenessInItsManifest()
        {
            XDocument manifest = XDocument.Parse(ReadEmbeddedManifest(typeof(Form1).Assembly.Location));

            var dpiAware = manifest.Descendants(XName.Get("dpiAware", WindowsSettings2005)).ToList();
            Assert.AreEqual(1, dpiAware.Count, "The exe manifest must have one dpiAware element:\n" + manifest);
            Assert.AreEqual("true", dpiAware[0].Value.Trim(), "dpiAware must be 'true' (System aware).");

            // On Windows 10 1607+ a dpiAwareness element would win over dpiAware.
            Assert.IsFalse(manifest.Descendants(XName.Get("dpiAwareness", WindowsSettings2016)).Any(),
                "The manifest must not set dpiAwareness; per-monitor awareness is out of scope.");

            var level = manifest.Descendants().Single(e => e.Name.LocalName == "requestedExecutionLevel");
            Assert.AreEqual("asInvoker", (string)level.Attribute("level"), "The app must not ask for elevation.");
        }

        [TestMethod]
        public void Form1_ScalesLinearlyWithTheDpi()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                LayoutFitTests.AssertTestHostIs96Dpi();

                using (var form = new Form1(Substitute.For<IOrderRepository>(), new CartService(), null,
                                            showReceiptDialogs: false))
                {
                    Assert.AreEqual(AutoScaleMode.Dpi, form.AutoScaleMode,
                        "AutoScaleMode.Font scales width and height by different factors on a scaled display.");
                    Assert.AreEqual(1f, form.LayoutScale, 0.0001f, "At 96 DPI code-built sizes must not be scaled.");
                }
            });
        }

        // ── Reading the RT_MANIFEST resource ──────────────────────────────────

        private const uint LoadLibraryAsDatafile = 0x2;
        private static readonly IntPtr RtManifest = (IntPtr)24;
        private static readonly IntPtr ManifestId = (IntPtr)1;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);

        [DllImport("kernel32.dll")]
        private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LockResource(IntPtr data);

        [DllImport("kernel32.dll")]
        private static extern uint SizeofResource(IntPtr module, IntPtr resource);

        private static string ReadEmbeddedManifest(string path)
        {
            IntPtr module = LoadLibraryEx(path, IntPtr.Zero, LoadLibraryAsDatafile);
            Assert.AreNotEqual(IntPtr.Zero, module, $"Could not open {path} (error {Marshal.GetLastWin32Error()}).");
            try
            {
                IntPtr resource = FindResource(module, ManifestId, RtManifest);
                Assert.AreNotEqual(IntPtr.Zero, resource, $"{path} has no embedded application manifest.");

                var bytes = new byte[SizeofResource(module, resource)];
                Marshal.Copy(LockResource(LoadResource(module, resource)), bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            }
            finally
            {
                FreeLibrary(module);
            }
        }
    }
}
