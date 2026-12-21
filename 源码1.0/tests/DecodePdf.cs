using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ZXing;
using ZXing.Common;

class DecodePdf
{
    [DllImport("pdfium.dll")]
    private static extern void FPDF_InitLibrary();
    [DllImport("pdfium.dll")]
    private static extern void FPDF_DestroyLibrary();
    [DllImport("pdfium.dll")]
    private static extern IntPtr FPDF_LoadMemDocument64(IntPtr data, UIntPtr size, IntPtr password);
    [DllImport("pdfium.dll")]
    private static extern void FPDF_CloseDocument(IntPtr doc);
    [DllImport("pdfium.dll")]
    private static extern int FPDF_GetPageCount(IntPtr doc);
    [DllImport("pdfium.dll")]
    private static extern IntPtr FPDF_LoadPage(IntPtr doc, int pageIndex);
    [DllImport("pdfium.dll")]
    private static extern void FPDF_ClosePage(IntPtr page);
    [DllImport("pdfium.dll")]
    private static extern float FPDF_GetPageWidthF(IntPtr page);
    [DllImport("pdfium.dll")]
    private static extern float FPDF_GetPageHeightF(IntPtr page);
    [DllImport("pdfium.dll")]
    private static extern IntPtr FPDFBitmap_Create(int width, int height, int alpha);
    [DllImport("pdfium.dll")]
    private static extern void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);
    [DllImport("pdfium.dll")]
    private static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);
    [DllImport("pdfium.dll")]
    private static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);
    [DllImport("pdfium.dll")]
    private static extern int FPDFBitmap_GetStride(IntPtr bitmap);
    [DllImport("pdfium.dll")]
    private static extern void FPDFBitmap_Destroy(IntPtr bitmap);

    private static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("BARCODE VERIFY FAILED: " + msg);
    }

    private static string[] ParseCsvLine(string line)
    {
        List<string> cols = new List<string>();
        StringBuilder cur = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else inQuotes = false;
                }
                else cur.Append(c);
            }
            else
            {
                if (c == '"') inQuotes = true;
                else if (c == ',') { cols.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
            }
        }
        cols.Add(cur.ToString());
        return cols.ToArray();
    }

    private static List<string[]> ReadCsvRows(string path)
    {
        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        List<string[]> rows = new List<string[]>();
        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;
            rows.Add(ParseCsvLine(line));
        }
        return rows;
    }

    private static int CountBytes(byte[] haystack, byte[] needle)
    {
        int count = 0;
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j]) { match = false; break; }
            }
            if (match) count++;
        }
        return count;
    }

    private static Bitmap RenderPageToBitmap(IntPtr page, int w, int h)
    {
        IntPtr bm = FPDFBitmap_Create(w, h, 0);
        try
        {
            FPDFBitmap_FillRect(bm, 0, 0, w, h, 0xFFFFFFFF);
            FPDF_RenderPageBitmap(bm, page, 0, 0, w, h, 0, 0);
            IntPtr buf = FPDFBitmap_GetBuffer(bm);
            int srcStride = FPDFBitmap_GetStride(bm);
            int rowBytes = w * 4;
            byte[] rowBuf = new byte[rowBytes];
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(IntPtr.Add(buf, y * srcStride), rowBuf, 0, rowBytes);
                    Marshal.Copy(rowBuf, 0, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return bmp;
        }
        finally
        {
            FPDFBitmap_Destroy(bm);
        }
    }

    private static BarcodeReader CreateReader(BarcodeFormat fmt)
    {
        BarcodeReader reader = new BarcodeReader();
        reader.AutoRotate = false;
        reader.Options = new DecodingOptions
        {
            TryHarder = true,
            TryInverted = false,
            PossibleFormats = new List<BarcodeFormat> { fmt }
        };
        return reader;
    }

    private static string DecodeCrop(Bitmap pageBmp, BarcodeReader reader, double xMm, double yMm, double wMm, double hMm, double scale)
    {
        int x = Math.Max(0, (int)Math.Round(xMm * scale));
        int y = Math.Max(0, (int)Math.Round(yMm * scale));
        int x2 = Math.Min(pageBmp.Width, (int)Math.Round((xMm + wMm) * scale));
        int y2 = Math.Min(pageBmp.Height, (int)Math.Round((yMm + hMm) * scale));
        Rectangle rect = new Rectangle(x, y, Math.Max(1, x2 - x), Math.Max(1, y2 - y));
        using (Bitmap crop = pageBmp.Clone(rect, PixelFormat.Format32bppRgb))
        {
            Result res = reader.Decode(crop);
            return res != null ? res.Text : null;
        }
    }

    private static IntPtr LoadPdf(byte[] data, out GCHandle handle)
    {
        handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        IntPtr doc = FPDF_LoadMemDocument64(handle.AddrOfPinnedObject(), (UIntPtr)data.Length, IntPtr.Zero);
        Assert(doc != IntPtr.Zero, "Failed to load PDF document");
        return doc;
    }

    private sealed class DieSpec
    {
        public int Ix;
        public double W, H;
        public int Number, Cols, Rows, Capacity;
        public double StepX, StepY, Margin;
    }

    public static int Main(string[] args)
    {
        try
        {
            return RunMain(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERR TYPE: " + ex.GetType().FullName);
            Console.Error.WriteLine("ERR MSG: " + ex.Message);
            Console.Error.WriteLine("ERR STACK: " + ex.StackTrace);
            return 1;
        }
    }

    private static int RunMain(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : Path.GetFullPath("验收1.0");
        string latestPath = Path.Combine(outDir, "latest.txt");
        string root = File.ReadAllText(latestPath, Encoding.UTF8).Trim();
        FPDF_InitLibrary();
        try
        {
            int total = 0;
            double[] widths = new double[] { 50, 63.5, 85, 70, 50, 50, 50, 50, 50 };
            BarcodeFormat[] formats = new BarcodeFormat[]
            {
                BarcodeFormat.CODE_128,
                BarcodeFormat.CODE_128,
                BarcodeFormat.CODE_39,
                BarcodeFormat.CODE_93,
                BarcodeFormat.ITF,
                BarcodeFormat.EAN_13,
                BarcodeFormat.EAN_8,
                BarcodeFormat.UPC_A,
                BarcodeFormat.CODE_128
            };

            for (int ix = 0; ix < 9; ix++)
            {
                string d = Directory.GetDirectories(Path.Combine(root, ix.ToString()))[0];
                byte[] data = File.ReadAllBytes(Path.Combine(d, "整批条码.pdf"));
                GCHandle hDoc;
                IntPtr doc = LoadPdf(data, out hDoc);
                try
                {
                    string[] codes = File.ReadAllLines(Path.Combine(d, "原始编号.txt"), Encoding.UTF8);
                    Assert(codes.Length == new HashSet<string>(codes).Count, "Duplicate codes in ix=" + ix);
                    if (ix == 0)
                    {
                        Assert(codes.Length == 2500, "ix=0 count");
                        Assert(codes[0] == "MU62720260600001G" && codes[2499] == "MU62720260602500G", "ix=0 range");
                    }
                    List<string[]> boxes = ReadCsvRows(Path.Combine(d, "分箱范围.csv"));
                    string[] svgs = Directory.GetFiles(Path.Combine(d, "每箱SVG"), "*.svg");
                    Assert(boxes.Count == FPDF_GetPageCount(doc) && boxes.Count == svgs.Length, "Page/box/svg count mismatch ix=" + ix);

                    BarcodeReader reader = CreateReader(formats[ix]);
                    int k = 0;
                    for (int no = 0; no < boxes.Count; no++)
                    {
                        string[] box = boxes[no];
                        IntPtr pg = FPDF_LoadPage(doc, no);
                        double mmW = FPDF_GetPageWidthF(pg) * 25.4 / 72.0;
                        double mmH = FPDF_GetPageHeightF(pg) * 25.4 / 72.0;
                        if (ix == 0) Assert(Math.Abs(mmW - 419) < 0.01 && Math.Abs(mmH - 182) < 0.01, "ix=0 dim " + mmW + "x" + mmH);
                        if (ix == 1) Assert(Math.Abs(mmW - 278.4) < 0.01 && Math.Abs(mmH - 443.4) < 0.01, "ix=1 dim " + mmW + "x" + mmH);

                        XDocument svg = XDocument.Load(Path.Combine(d, "每箱SVG", string.Format("箱_{0:D4}.svg", no + 1)));
                        List<string> group = svg.Descendants().Where(e => e.Name.LocalName == "title").Select(e => e.Value).ToList();
                        int boxCount = int.Parse(box[1], CultureInfo.InvariantCulture);
                        Assert(group.Count == boxCount, "SVG group count mismatch");
                        for (int gi = 0; gi < group.Count; gi++)
                            Assert(group[gi] == codes[k + gi], "SVG code mismatch");
                        Assert(box[2].TrimStart('\'') == group[0] && box[3].TrimStart('\'') == group[group.Count - 1], "Box range csv mismatch");

                        double scale = 12.0;
                        int pxW = (int)Math.Round(mmW * scale);
                        int pxH = (int)Math.Round(mmH * scale);
                        using (Bitmap im = RenderPageToBitmap(pg, pxW, pxH))
                        {
                            FPDF_ClosePage(pg);
                            if (ix == 0 && no == 0)
                            {
                                using (Bitmap single = im.Clone(new Rectangle(72, 72, 600, 168), PixelFormat.Format32bppRgb))
                                    single.Save(Path.Combine(outDir, "single.png"), ImageFormat.Png);
                                using (Bitmap sheet = new Bitmap(im, new Size(1508, 655)))
                                    sheet.Save(Path.Combine(outDir, "sheet.png"), ImageFormat.Png);
                            }

                            int cols = ix == 1 ? 4 : 8;
                            double bw = widths[ix];
                            double bh = ix == 1 ? 21.8 : 14.0;
                            double dx = ix == 1 ? 2.8 : 1.0;
                            double dy = 12.0;
                            double margin = ix == 1 ? 8.0 : 6.0;

                            for (int i = 0; i < group.Count; i++)
                            {
                                string expected = group[i];
                                double x = margin + (i % cols) * (bw + dx);
                                double y = margin + (i / cols) * (bh + dy);
                                string decoded = DecodeCrop(im, reader, x, y, bw, bh, scale);
                                if (decoded == null && ix == 7)
                                {
                                    BarcodeReader eanReader = CreateReader(BarcodeFormat.EAN_13);
                                    decoded = DecodeCrop(im, eanReader, x, y, bw, bh, scale);
                                }
                                bool ok = decoded != null && (decoded == expected || (ix == 7 && decoded == "0" + expected));
                                Assert(ok, "Decode fail ix=" + ix + " k=" + k + " expected=" + expected + " got=" + (decoded ?? "<null>"));
                                k++;
                            }
                        }
                    }
                    Assert(k == codes.Length, "Total decoded mismatch ix=" + ix);
                    Console.WriteLine(ix + " " + k + " OK");
                    total += k;
                }
                finally
                {
                    FPDF_CloseDocument(doc);
                    hDoc.Free();
                }
            }
            Console.WriteLine("Verified " + total);

            DieSpec[] dieSpecs = new DieSpec[]
            {
                new DieSpec { Ix = 9, W = 210, H = 297, Number = 112, Cols = 3, Rows = 10, Capacity = 30, StepX = 53, StepY = 28, Margin = 1 },
                new DieSpec { Ix = 10, W = 135.25, H = 72.75, Number = 53, Cols = 2, Rows = 2, Capacity = 4, StepX = 51, StepY = 26, Margin = 1.5 },
                new DieSpec { Ix = 11, W = 168, H = 60, Number = 9, Cols = 3, Rows = 3, Capacity = 9, StepX = 52, StepY = 16, Margin = 1 },
                new DieSpec { Ix = 12, W = 435, H = 196, Number = 2500, Cols = 8, Rows = 7, Capacity = 50, StepX = 53, StepY = 28, Margin = 1 },
                new DieSpec { Ix = 13, W = 220, H = 110, Number = 51, Cols = 4, Rows = 4, Capacity = 16, StepX = 51, StepY = 26, Margin = 1 }
            };

            byte[] cutContourBytes = Encoding.ASCII.GetBytes("/CutContour");
            Regex pathPairRe = new Regex(@"[ML]([\d.]+) ([\d.]+)");
            BarcodeReader code128Reader = CreateReader(BarcodeFormat.CODE_128);

            foreach (DieSpec spec in dieSpecs)
            {
                string d = Directory.GetDirectories(Path.Combine(root, spec.Ix.ToString()))[0];
                string[] codes = File.ReadAllLines(Path.Combine(d, "原始编号.txt"), Encoding.UTF8);
                Assert(codes.Length == spec.Number && codes[0] == "MU62720260600001G", "Die codes mismatch ix=" + spec.Ix);

                string[] files = Directory.GetFiles(Path.Combine(d, "每箱SVG"), "*.svg").OrderBy(p => p, StringComparer.Ordinal).ToArray();
                byte[][] pdfBytes = new byte[][]
                {
                    File.ReadAllBytes(Path.Combine(d, "整批条码.pdf")),
                    File.ReadAllBytes(Path.Combine(d, "刀线.pdf")),
                    File.ReadAllBytes(Path.Combine(d, "条码与刀线.pdf"))
                };
                Assert(CountBytes(pdfBytes[0], cutContourBytes) == 0, "CutContour unexpected in 整批条码.pdf ix=" + spec.Ix);
                Assert(CountBytes(pdfBytes[1], cutContourBytes) > 0, "CutContour missing in 刀线.pdf ix=" + spec.Ix);
                Assert(CountBytes(pdfBytes[2], cutContourBytes) > 0, "CutContour missing in 条码与刀线.pdf ix=" + spec.Ix);

                GCHandle[] handles = new GCHandle[3];
                IntPtr[] docs = new IntPtr[3];
                for (int j = 0; j < 3; j++)
                    docs[j] = LoadPdf(pdfBytes[j], out handles[j]);

                try
                {
                    for (int j = 0; j < 3; j++)
                        Assert(FPDF_GetPageCount(docs[j]) == files.Length, "Die pdf page count mismatch ix=" + spec.Ix);

                    List<string[]> boxes = ReadCsvRows(Path.Combine(d, "分箱范围.csv"));
                    List<string[]> detail = ReadCsvRows(Path.Combine(d, "流水明细.csv"));

                    int k = 0;
                    for (int no = 0; no < files.Length; no++)
                    {
                        string file = files[no];
                        List<string> group = XDocument.Load(file).Descendants().Where(e => e.Name.LocalName == "title").Select(e => e.Value).ToList();
                        List<XElement> cuts = XDocument.Load(Path.Combine(d, "刀线SVG", Path.GetFileName(file))).Descendants().Where(e => e.Name.LocalName == "path").ToList();
                        Assert(cuts.Count == (spec.Ix == 10 || spec.Ix == 13 ? 1 : group.Count), "Cut path count mismatch ix=" + spec.Ix);
                        for (int gi = 0; gi < group.Count; gi++)
                            Assert(group[gi] == codes[k + gi], "Die SVG code mismatch");

                        HashSet<string> edges = new HashSet<string>();
                        foreach (XElement cut in cuts)
                        {
                            string pathStr = cut.Attribute("d").Value;
                            MatchCollection matches = pathPairRe.Matches(pathStr);
                            List<Tuple<double, double>> pairs = new List<Tuple<double, double>>();
                            foreach (Match m in matches)
                            {
                                pairs.Add(Tuple.Create(
                                    double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                                    double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)));
                            }
                            if (spec.Ix == 10 || spec.Ix == 13)
                            {
                                double b = spec.Ix == 10 ? 6.0 : 5.0;
                                Assert(pairs.Count == 4 &&
                                    Math.Abs(pairs[0].Item1 - b) < 1e-6 && Math.Abs(pairs[0].Item2 - b) < 1e-6 &&
                                    Math.Abs(pairs[1].Item1 - (spec.W - b)) < 1e-6 && Math.Abs(pairs[1].Item2 - b) < 1e-6 &&
                                    Math.Abs(pairs[2].Item1 - (spec.W - b)) < 1e-6 && Math.Abs(pairs[2].Item2 - (spec.H - b)) < 1e-6 &&
                                    Math.Abs(pairs[3].Item1 - b) < 1e-6 && Math.Abs(pairs[3].Item2 - (spec.H - b)) < 1e-6,
                                    "Outer die contour coordinates mismatch ix=" + spec.Ix);
                                StringBuilder pb = new StringBuilder();
                                for (int pi = 0; pi < pairs.Count; pi++)
                                {
                                    if (pi > 0) pb.Append(' ');
                                    pb.Append(pairs[pi].Item1.ToString("G", CultureInfo.InvariantCulture));
                                    pb.Append(' ');
                                    pb.Append(pairs[pi].Item2.ToString("G", CultureInfo.InvariantCulture));
                                    pb.Append(pi == 0 ? " m" : " l");
                                }
                                pb.Append(" h");
                                byte[] pdfPath = Encoding.ASCII.GetBytes(pb.ToString());
                                Assert(CountBytes(pdfBytes[1], pdfPath) == files.Length && CountBytes(pdfBytes[2], pdfPath) == files.Length, "PDF die path count mismatch ix=" + spec.Ix);
                            }
                            if (pathStr.EndsWith("Z")) pairs.Add(pairs[0]);
                            for (int pi = 0; pi < pairs.Count - 1; pi++)
                            {
                                string aKey = pairs[pi].Item1.ToString("0.#####", CultureInfo.InvariantCulture) + "," + pairs[pi].Item2.ToString("0.#####", CultureInfo.InvariantCulture);
                                string bKey = pairs[pi + 1].Item1.ToString("0.#####", CultureInfo.InvariantCulture) + "," + pairs[pi + 1].Item2.ToString("0.#####", CultureInfo.InvariantCulture);
                                string edgeKey = string.CompareOrdinal(aKey, bKey) <= 0 ? (aKey + "|" + bKey) : (bKey + "|" + aKey);
                                Assert(!edges.Contains(edgeKey), "Duplicate cut edge ix=" + spec.Ix + " edge=" + edgeKey);
                                edges.Add(edgeKey);
                            }
                        }
                        if (spec.Ix == 11) Assert(edges.Count == 24, "ix=11 shared edges count expected 24 got " + edges.Count);

                        IntPtr[] pages = new IntPtr[3];
                        for (int j = 0; j < 3; j++)
                        {
                            pages[j] = FPDF_LoadPage(docs[j], no);
                            double pw = FPDF_GetPageWidthF(pages[j]) * 25.4 / 72.0;
                            double ph = FPDF_GetPageHeightF(pages[j]) * 25.4 / 72.0;
                            Assert(Math.Abs(pw - spec.W) < 0.002 && Math.Abs(ph - spec.H) < 0.002, "Die page dim mismatch ix=" + spec.Ix);
                        }

                        double scale = 12.0;
                        int pxW = (int)Math.Round(spec.W * scale);
                        int pxH = (int)Math.Round(spec.H * scale);
                        using (Bitmap im = RenderPageToBitmap(pages[2], pxW, pxH))
                        {
                            for (int j = 0; j < 3; j++) FPDF_ClosePage(pages[j]);

                            for (int i = 0; i < group.Count; i++)
                            {
                                string expected = group[i];
                                double x = (spec.W - 50.0 - (spec.Cols - 1) * spec.StepX) / 2.0 + (i % spec.Cols) * spec.StepX;
                                double y = (spec.H - 14.0 - (spec.Rows - 1) * spec.StepY) / 2.0 + (i / spec.Cols) * spec.StepY;
                                string decoded = DecodeCrop(im, code128Reader, x, y, 50.0, 14.0, scale);
                                Assert(decoded == expected, "Die decode fail ix=" + spec.Ix + " k=" + k + " expected=" + expected + " got=" + (decoded ?? "<null>"));

                                string[] det = detail[k];
                                Assert(int.Parse(det[5], CultureInfo.InvariantCulture) == no + 1, "detail page mismatch");
                                Assert(det[4] == expected, "detail code mismatch");
                                Assert(int.Parse(det[0], CultureInfo.InvariantCulture) == k / 50 + 1, "detail box mismatch");
                                Assert(int.Parse(det[1], CultureInfo.InvariantCulture) == k % 50 + 1, "detail seq mismatch");
                                int minP = int.Parse(boxes[k / 50][4], CultureInfo.InvariantCulture);
                                int maxP = int.Parse(boxes[k / 50][5], CultureInfo.InvariantCulture);
                                Assert(minP <= no + 1 && no + 1 <= maxP, "box page span mismatch");
                                k++;
                            }
                        }
                    }
                    Assert(k == spec.Number, "Die total mismatch ix=" + spec.Ix);
                    Console.WriteLine(spec.Ix + " " + k + " OK (" + spec.W + "x" + spec.H + ") pages=" + files.Length);
                    total += k;
                }
                finally
                {
                    for (int j = 0; j < 3; j++)
                    {
                        FPDF_CloseDocument(docs[j]);
                        handles[j].Free();
                    }
                }
            }
            Console.WriteLine("All verified " + total);
            return 0;
        }
        finally
        {
            FPDF_DestroyLibrary();
        }
    }
}
