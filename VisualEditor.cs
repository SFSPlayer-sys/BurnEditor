using System.Text;
using SFS.Parts;
using SFS.UI.ModGUI;
using UnityEngine;
using UnityEngine.UI;

namespace BurnEditor
{
    //烧灼可视化编辑器
    public class VisualEditor : MonoBehaviour
    {
        static VisualEditor instance;
        //画布像素尺寸
        const int CANVAS_W = 360, CANVAS_H = 378;
        const int X_COUNT = 12, Y_COUNT = 26;

        Part[] parts;
        float[] xVals;
        float[] yVals;
        float left, right, top, bottom;
        int[] topIndices;
        int[] bottomIndices;
        bool activeIsTop;
        bool linked;
        Texture2D canvasTex;
        RawImage canvasImage;
        int activeIndex = -1;
        bool dragging;
        bool hasPress;
        Vector2 pressPos;

        //打开编辑器
        public static void Open(Part[] parts, string initialTop, string initialBottom, float angle)
        {
            if (instance != null) return;
            GameObject holder = Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, "BurnEditor Visual");
            Builder.CreateBox(holder.transform, 5000, 5000, 0, 0, 0.3f);
            Window win = Builder.CreateWindow(holder.transform, 92100, 500, 560, 0, 0, true, true, 1f, "BurnEditor");
            instance = holder.AddComponent<VisualEditor>();
            instance.Init(parts, initialTop, initialBottom, angle, win);
        }

        void Init(Part[] parts, string initialTop, string initialBottom, float angle, Window win)
        {
            this.parts = parts;
            //参考部件取InstanceID最小的
            Part refPart = parts[0];
            for (int i = 1; i < parts.Length; i++)
                if (parts[i] != null && parts[i].GetInstanceID() < refPart.GetInstanceID()) refPart = parts[i];
            //按烧灼角度旋转顶点求边界
            float xMin, xMax, yMin, yMax;
            if (!GetPartBounds(refPart, angle, out xMin, out xMax, out yMin, out yMax))
            {
                xMin = -1f; xMax = 1f; yMin = -1f; yMax = 1f;
            }
            float padX = (xMax - xMin) * 0.02f, padY = (yMax - yMin) * 0.02f;
            left = xMin - padX; right = xMax + padX; bottom = yMin - padY; top = yMax + padY;
            xVals = new float[X_COUNT];
            for (int i = 0; i < X_COUNT; i++) xVals[i] = left + (right - left) * (i + 0.5f) / X_COUNT;
            yVals = new float[Y_COUNT];
            for (int i = 0; i < Y_COUNT; i++) yVals[i] = bottom + (top - bottom) * (i + 0.5f) / Y_COUNT;

            topIndices = new int[xVals.Length];
            if (!LoadIndices(initialTop, topIndices))
                for (int i = 0; i < topIndices.Length; i++) topIndices[i] = i;
            bottomIndices = new int[xVals.Length];
            if (!LoadIndices(initialBottom, bottomIndices))
                for (int i = 0; i < bottomIndices.Length; i++) bottomIndices[i] = yVals.Length - 1;

            //垂直布局自动排列
            win.CreateLayoutGroup(Type.Vertical, TextAnchor.UpperCenter, 8f);
            //画布按钮拦截触摸
            var canvasBtn = Builder.CreateButton(win.ChildrenHolder, CANVAS_W, CANVAS_H, 0, 0, null, "");
            //纹理显示层
            GameObject canvasGO = new GameObject("EditorCanvas", typeof(RectTransform), typeof(RawImage));
            canvasGO.transform.SetParent(canvasBtn.rectTransform, false);
            canvasImage = canvasGO.GetComponent<RawImage>();
            RectTransform crt = canvasImage.rectTransform;
            crt.sizeDelta = new Vector2(CANVAS_W, CANVAS_H);
            crt.localPosition = Vector3.zero;
            canvasTex = new Texture2D(CANVAS_W, CANVAS_H, TextureFormat.RGBA32, false);
            canvasImage.texture = canvasTex;
            Redraw();

            //按钮行
            Container row = Builder.CreateContainer(win.ChildrenHolder, 0, 0);
            row.Size = new Vector2(480, 44);
            row.CreateLayoutGroup(Type.Horizontal, TextAnchor.MiddleCenter, 12f);
            Builder.CreateButton(row, 86, 44, 0, 0, ResetAll, "Reset");
            Builder.CreateButton(row, 86, 44, 0, 0, Smooth, "Smooth");
            Builder.CreateButton(row, 86, 44, 0, 0, Symmetry, "Symmetry");
            var linkBtn = Builder.CreateButton(row, 86, 44, 0, 0, null, "Link: Off");
            linkBtn.OnClick = () =>
            {
                linked = !linked;
                linkBtn.Text = linked ? "Link: On" : "Link: Off";
            };
            Builder.CreateButton(row, 86, 44, 0, 0, Close, "Close");
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            if (canvasImage == null) return;
            //鼠标转画布像素
            RectTransform rt = canvasImage.rectTransform;
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, Input.mousePosition, cam, out local)) return;
            float px = (local.x / rt.rect.width + 0.5f) * CANVAS_W;
            float py = (local.y / rt.rect.height + 0.5f) * CANVAS_H;
            if (px < 0f || px > CANVAS_W || py < 0f || py > CANVAS_H) return;

            if (Input.GetMouseButtonDown(0))
            {
                activeIndex = FindHandle(px, py, out activeIsTop);
                dragging = activeIndex >= 0;
                hasPress = !dragging;
                pressPos = new Vector2(px, py);
            }
            else if (dragging && Input.GetMouseButton(0))
            {
                int[] arr = activeIsTop ? topIndices : bottomIndices;
                int best = SnapY(WorldY(py));
                if (best != arr[activeIndex])
                {
                    arr[activeIndex] = best;
                    if (linked) (activeIsTop ? bottomIndices : topIndices)[activeIndex] = best;
                    Redraw();
                    Apply();
                }
            }
            else if (Input.GetMouseButtonUp(0))
            {
                if (dragging)
                {
                    dragging = false;
                    activeIndex = -1;
                }
                else if (hasPress && Vector2.Distance(pressPos, new Vector2(px, py)) < 5f)
                {
                    //点击空白吸附最近的曲线位点
                    int xi = SnapX(WorldX(px));
                    int yi = SnapY(WorldY(py));
                    if (linked)
                    {
                        if (topIndices[xi] != yi || bottomIndices[xi] != yi)
                        {
                            topIndices[xi] = yi;
                            bottomIndices[xi] = yi;
                            Redraw();
                            Apply();
                        }
                    }
                    else if (Mathf.Abs(Py(yVals[topIndices[xi]]) - py) <= Mathf.Abs(Py(yVals[bottomIndices[xi]]) - py))
                    {
                        if (topIndices[xi] != yi) { topIndices[xi] = yi; Redraw(); Apply(); }
                    }
                    else
                    {
                        if (bottomIndices[xi] != yi) { bottomIndices[xi] = yi; Redraw(); Apply(); }
                    }
                }
                hasPress = false;
            }
        }

        //加载已有数据
        bool LoadIndices(string text, int[] arr)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] vals = text.Split(',');
            if (vals.Length < xVals.Length * 6) return false;
            try
            {
                for (int i = 0; i < xVals.Length; i++)
                {
                    //每组6个值,第2个是顶点高度(×100)
                    float h = float.Parse(vals[i * 6 + 1], System.Globalization.CultureInfo.InvariantCulture) / 100f;
                    arr[i] = SnapY(h - 0.06f);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        //生成表面字符串
        string BuildSurfaceString(int[] arr)
        {
            StringBuilder sb = new StringBuilder(xVals.Length * 18);
            for (int i = 0; i < xVals.Length; i++)
            {
                float y = yVals[arr[i]] + 0.06f;
                sb.Append(Mathf.RoundToInt(xVals[i] * 100f)).Append(',').Append(Mathf.RoundToInt(y * 100f)).Append(',');
                sb.Append(Mathf.RoundToInt((xVals[i] + 0.01f) * 100f)).Append(',').Append(Mathf.RoundToInt(y * 100f)).Append(',');
                sb.Append(Mathf.RoundToInt((xVals[i] - 0.01f) * 100f)).Append(',').Append(Mathf.RoundToInt(y * 100f)).Append(',');
            }
            return sb.ToString();
        }

        //应用top与bottom到所有部件
        void Apply()
        {
            string top = BuildSurfaceString(topIndices);
            string bottom = BuildSurfaceString(bottomIndices);
            foreach (var part in parts)
            {
                if (part == null) continue;
                if (!PartStatsPatch.partBurnParams.ContainsKey(part))
                    PartStatsPatch.partBurnParams[part] = new BurnParameters();
                PartStatsPatch.partBurnParams[part].Top = top;
                PartStatsPatch.partBurnParams[part].Bottom = bottom;
                PartStatsPatch.ApplyBurnEffect(part, PartStatsPatch.partBurnParams[part]);
            }
        }

        //重绘画布
        void Redraw()
        {
            Color bg = new Color(0.35f, 0.35f, 0.38f, 1f);
            Color poly = Color.Lerp(bg, Color.black, 0.78f);
            Color gridX = Color.Lerp(bg, Color.black, 0.15f);
            Color gridY = Color.Lerp(bg, Color.black, 0.12f);
            Color handle = new Color(0.86f, 0.85f, 0.4f, 1f);
            Color handleB = new Color(0.35f, 0.6f, 0.95f, 1f);
            Color bottomLine = new Color(0.45f, 0.75f, 1f, 1f);
            Color dark = new Color(0.04f, 0.04f, 0.04f, 1f);
            Color mark = Color.Lerp(bg, Color.black, 0.3f);

            Color[] px = new Color[CANVAS_W * CANVAS_H];
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            canvasTex.SetPixels(px);

            for (int i = 0; i < xVals.Length; i++)
            {
                int x = Px(xVals[i]);
                DrawLine(canvasTex, x, 0, x, CANVAS_H - 1, gridX);
            }
            for (int i = 0; i < yVals.Length; i++)
            {
                int y = Py(yVals[i]);
                DrawLine(canvasTex, 0, y, CANVAS_W - 1, y, gridY);
            }

            int n = xVals.Length;
            int[] txs = new int[n + 2];
            int[] tys = new int[n + 2];
            int[] bxs = new int[n + 2];
            int[] bys = new int[n + 2];
            txs[0] = Px(left); tys[0] = Py(yVals[topIndices[0]]);
            bxs[0] = Px(left); bys[0] = Py(yVals[bottomIndices[0]]);
            for (int i = 0; i < n; i++)
            {
                txs[i + 1] = Px(xVals[i]); tys[i + 1] = Py(yVals[topIndices[i]]);
                bxs[i + 1] = Px(xVals[i]); bys[i + 1] = Py(yVals[bottomIndices[i]]);
            }
            txs[n + 1] = Px(right); tys[n + 1] = Py(yVals[topIndices[n - 1]]);
            bxs[n + 1] = Px(right); bys[n + 1] = Py(yVals[bottomIndices[n - 1]]);

            //烧蚀区域(top与bottom之间)
            int m = n + 2;
            int[] fxs = new int[m * 2];
            int[] fys = new int[m * 2];
            for (int i = 0; i < m; i++) { fxs[i] = txs[i]; fys[i] = tys[i]; }
            for (int i = 0; i < m; i++) { fxs[m + i] = bxs[m - 1 - i]; fys[m + i] = bys[m - 1 - i]; }
            FillPolygon(canvasTex, fxs, fys, poly);

            //top轮廓
            DrawOutline(txs, tys, 3, Color.white);
            //bottom轮廓
            DrawOutline(bxs, bys, 3, bottomLine);

            //top手柄
            for (int i = 0; i < n; i++)
            {
                int cx = Px(xVals[i]), cy = Py(yVals[topIndices[i]]);
                FillCircle(canvasTex, cx, cy, 8, handle);
                StrokeCircle(canvasTex, cx, cy, 8, 2, dark);
                FillCircle(canvasTex, cx, cy, 3, dark);
            }

            //bottom手柄
            for (int i = 0; i < n; i++)
            {
                int cx = Px(xVals[i]), cy = Py(yVals[bottomIndices[i]]);
                FillCircle(canvasTex, cx, cy, 8, handleB);
                StrokeCircle(canvasTex, cx, cy, 8, 2, dark);
                FillCircle(canvasTex, cx, cy, 3, dark);
            }

            StrokeDashedCircle(canvasTex, Px(left), Py(yVals[topIndices[0]]), 4, mark);
            StrokeDashedCircle(canvasTex, Px(right), Py(yVals[topIndices[n - 1]]), 4, mark);
            StrokeDashedCircle(canvasTex, Px(left), Py(yVals[bottomIndices[0]]), 4, mark);
            StrokeDashedCircle(canvasTex, Px(right), Py(yVals[bottomIndices[n - 1]]), 4, mark);

            canvasTex.Apply();
        }

        //折线轮廓
        void DrawOutline(int[] xs, int[] ys, int thickness, Color c)
        {
            for (int i = 0; i < xs.Length - 1; i++)
                DrawThickLine(canvasTex, xs[i], ys[i], xs[i + 1], ys[i + 1], thickness, c);
        }

        //重置
        void ResetAll()
        {
            for (int i = 0; i < topIndices.Length; i++) topIndices[i] = i;
            if (linked) System.Array.Copy(topIndices, bottomIndices, topIndices.Length);
            else for (int i = 0; i < bottomIndices.Length; i++) bottomIndices[i] = yVals.Length - 1;
            Redraw();
            Apply();
        }

        //平滑
        void Smooth()
        {
            SmoothArr(topIndices);
            if (linked) System.Array.Copy(topIndices, bottomIndices, topIndices.Length);
            else SmoothArr(bottomIndices);
            Redraw();
            Apply();
        }

        void SmoothArr(int[] arr)
        {
            for (int iter = 0; iter < 3; iter++)
                for (int i = 1; i < arr.Length - 1; i++)
                    arr[i] = Mathf.RoundToInt((arr[i - 1] + arr[i + 1]) / 2f);
        }

        //对称
        void Symmetry()
        {
            int mid = xVals.Length / 2;
            for (int i = 0; i < mid; i++)
                topIndices[xVals.Length - 1 - i] = topIndices[i];
            if (linked) System.Array.Copy(topIndices, bottomIndices, topIndices.Length);
            else
                for (int i = 0; i < mid; i++)
                    bottomIndices[xVals.Length - 1 - i] = bottomIndices[i];
            Redraw();
            Apply();
        }

        //关闭
        void Close()
        {
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            instance = null;
            if (canvasTex != null) Destroy(canvasTex);
        }

        //最近手柄
        int FindHandle(float px, float py, out bool isTop)
        {
            int distTop = FindNearest(px, py, topIndices, out int ti);
            int distBot = FindNearest(px, py, bottomIndices, out int bi);
            if (distTop < 32f || distBot < 32f)
            {
                if (distTop <= distBot) { isTop = true; return ti; }
                isTop = false;
                return bi;
            }
            isTop = true;
            return -1;
        }

        int FindNearest(float px, float py, int[] arr, out int index)
        {
            int best = -1;
            float minD = 32f;
            for (int i = 0; i < xVals.Length; i++)
            {
                float cx = Px(xVals[i]), cy = Py(yVals[arr[i]]);
                float d = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                if (d < minD) { minD = d; best = i; }
            }
            index = best;
            return (int)minD;
        }

        int SnapX(float wx)
        {
            int best = 0;
            float minD = Mathf.Abs(wx - xVals[0]);
            for (int i = 1; i < xVals.Length; i++)
            {
                float d = Mathf.Abs(wx - xVals[i]);
                if (d < minD) { minD = d; best = i; }
            }
            return best;
        }

        int SnapY(float wy)
        {
            int best = 0;
            float minD = Mathf.Abs(wy - yVals[0]);
            for (int i = 1; i < yVals.Length; i++)
            {
                float d = Mathf.Abs(wy - yVals[i]);
                if (d < minD) { minD = d; best = i; }
            }
            return best;
        }

        //按角度旋转顶点求部件边界
        static bool GetPartBounds(Part part, float angle, out float xMin, out float xMax, out float yMin, out float yMax)
        {
            xMin = float.MaxValue; xMax = float.MinValue;
            yMin = float.MaxValue; yMax = float.MinValue;
            Matrix2x2 rotate = Matrix2x2.Angle((-angle + 90f) * Mathf.Deg2Rad);
            var filters = part.GetComponentsInChildren<MeshFilter>(true);
            bool found = false;
            foreach (var f in filters)
            {
                if (f == null || f.sharedMesh == null) continue;
                foreach (var v in f.sharedMesh.vertices)
                {
                    Vector2 p = part.transform.InverseTransformPoint(f.transform.TransformPoint(v)) * rotate;
                    xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
                    yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
                    found = true;
                }
            }
            return found;
        }

        float WorldX(float px) { return left + px / CANVAS_W * (right - left); }
        float WorldY(float py) { return bottom + py / CANVAS_H * (top - bottom); }
        int Px(float wx) { return Mathf.RoundToInt((wx - left) / (right - left) * CANVAS_W); }
        int Py(float wy) { return Mathf.RoundToInt((wy - bottom) / (top - bottom) * CANVAS_H); }

        static void DrawLine(Texture2D tex, int x0, int y0, int x1, int y1, Color c)
        {
            int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;
            for (;;)
            {
                if (x0 >= 0 && x0 < tex.width && y0 >= 0 && y0 < tex.height) tex.SetPixel(x0, y0, c);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }
            }
        }

        static void DrawThickLine(Texture2D tex, int x0, int y0, int x1, int y1, int thickness, Color c)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
            int r = Mathf.Max(1, thickness / 2);
            for (int i = 0; i <= steps; i++)
            {
                float t = steps == 0 ? 0f : (float)i / steps;
                FillCircle(tex, Mathf.RoundToInt(Mathf.Lerp(x0, x1, t)), Mathf.RoundToInt(Mathf.Lerp(y0, y1, t)), r, c);
            }
        }

        static void FillCircle(Texture2D tex, int cx, int cy, int r, Color c)
        {
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (x >= 0 && x < tex.width && y >= 0 && y < tex.height)
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) tex.SetPixel(x, y, c);
        }

        static void StrokeCircle(Texture2D tex, int cx, int cy, int r, int thickness, Color c)
        {
            int r2 = r + thickness;
            for (int y = cy - r2; y <= cy + r2; y++)
                for (int x = cx - r2; x <= cx + r2; x++)
                {
                    int d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (d >= (r - thickness) * (r - thickness) && d <= r2 * r2)
                        if (x >= 0 && x < tex.width && y >= 0 && y < tex.height) tex.SetPixel(x, y, c);
                }
        }

        static void StrokeDashedCircle(Texture2D tex, int cx, int cy, int r, Color c)
        {
            for (int a = 0; a < 360; a += 8)
            {
                if ((a / 8) % 2 != 0) continue;
                int x = cx + Mathf.RoundToInt(Mathf.Cos(a * Mathf.Deg2Rad) * r);
                int y = cy + Mathf.RoundToInt(Mathf.Sin(a * Mathf.Deg2Rad) * r);
                if (x >= 0 && x < tex.width && y >= 0 && y < tex.height) tex.SetPixel(x, y, c);
            }
        }

        //扫描线多边形填充
        static void FillPolygon(Texture2D tex, int[] xs, int[] ys, Color c)
        {
            int n = xs.Length;
            int minY = int.MaxValue, maxY = int.MinValue;
            for (int i = 0; i < n; i++)
            {
                if (ys[i] < minY) minY = ys[i];
                if (ys[i] > maxY) maxY = ys[i];
            }
            float[] inter = new float[n];
            for (int y = Mathf.Max(minY, 0); y <= Mathf.Min(maxY, tex.height - 1); y++)
            {
                int count = 0;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if ((ys[i] <= y && ys[j] > y) || (ys[j] <= y && ys[i] > y))
                        inter[count++] = xs[i] + (float)(y - ys[i]) / (ys[j] - ys[i]) * (xs[j] - xs[i]);
                }
                for (int a = 1; a < count; a++)
                {
                    float v = inter[a];
                    int b = a - 1;
                    while (b >= 0 && inter[b] > v) { inter[b + 1] = inter[b]; b--; }
                    inter[b + 1] = v;
                }
                for (int a = 0; a + 1 < count; a += 2)
                {
                    int x0 = Mathf.CeilToInt(inter[a]);
                    int x1 = Mathf.FloorToInt(inter[a + 1]);
                    for (int x = Mathf.Max(x0, 0); x <= Mathf.Min(x1, tex.width - 1); x++)
                        tex.SetPixel(x, y, c);
                }
            }
        }
    }
}
