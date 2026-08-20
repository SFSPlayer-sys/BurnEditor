using HarmonyLib;
using UnityEngine;
using SFS.Parts;
using SFS.Parts.Modules;
using SFS.UI;
using SFS.Input;

namespace BurnEditor
{
    //烧灼数值滑块
    [HarmonyPatch(typeof(Part))]
    public class PartStatsPatch
    {
        public static System.Collections.Generic.Dictionary<Part, BurnParameters> partBurnParams =
            new System.Collections.Generic.Dictionary<Part, BurnParameters>();

        [HarmonyPatch("DrawPartStats")]
        [HarmonyPostfix]
        public static void DrawPartStats_Postfix(Part __instance, Part[] allParts, StatsMenu drawer, PartDrawSettings settings)
        {
            if (!settings.build)
            {
                return;
            }

            try
            {
                Part displayPart = __instance;
                if (allParts != null && allParts.Length > 0)
                {
                    displayPart = allParts[0];
                    foreach (var p in allParts)
                    {
                        if (p.GetInstanceID() < displayPart.GetInstanceID())
                            displayPart = p;
                    }
                }
                //刷新参数
                if (!partBurnParams.ContainsKey(displayPart))
                    partBurnParams[displayPart] = new BurnParameters();
                LoadSavedBurnData(displayPart, partBurnParams[displayPart]);
                var burnParams = partBurnParams[displayPart];

                //绘制燃烧角度滑块
                drawer.DrawSlider(
                    -500,
                    () => $"Burn Angle: {burnParams.BurnAngle:F0}°",
                    () => "0° - 360°",
                    () => burnParams.BurnAngle / 360f,
                    (value, fromInput) => {
                        float newAngle = Mathf.Round((value * 360f) / 15f) * 15f;
                        foreach (var part in allParts) {
                            if (!partBurnParams.ContainsKey(part))
                                partBurnParams[part] = new BurnParameters();
                            partBurnParams[part].BurnAngle = newAngle;
                            ApplyBurnEffect(part, partBurnParams[part]);
                        }
                    },
                    (updateAction) => {
                        burnParams.OnBurnAngleChanged += updateAction;
                    },
                    (updateAction) => {
                        burnParams.OnBurnAngleChanged -= updateAction;
                    },
                    false
                );

                //绘制燃烧强度滑块
                drawer.DrawSlider(
                    -501,
                    () => $"Burn Intensity: {burnParams.BurnIntensity:F2}",
                    () => "0.00 - 1.50",
                    () => burnParams.BurnIntensity / 1.5f,
                    (value, fromInput) => {
                        float newIntensity = Mathf.Round((value * 1.5f) / 0.05f) * 0.05f;
                        foreach (var part in allParts) {
                            if (!partBurnParams.ContainsKey(part))
                                partBurnParams[part] = new BurnParameters();
                            partBurnParams[part].BurnIntensity = newIntensity;
                            ApplyBurnEffect(part, partBurnParams[part]);
                        }
                    },
                    (updateAction) => {
                        burnParams.OnBurnIntensityChanged += updateAction;
                    },
                    (updateAction) => {
                        burnParams.OnBurnIntensityChanged -= updateAction;
                    },
                    false
                );

                //绘制X滑块
                drawer.DrawSlider(
                    -502,
                    () => $"Burn X: {burnParams.X:F2}",
                    () => "0.00 - 2.00",
                    () => Mathf.InverseLerp(0f, 2f, burnParams.X),
                    (value, fromInput) => {
                        float newX = Mathf.Round(Mathf.Lerp(0f, 2f, value) / 0.01f) * 0.01f;
                        newX = Mathf.Clamp(newX, 0f, 2f);
                        foreach (var part in allParts) {
                            if (!partBurnParams.ContainsKey(part))
                                partBurnParams[part] = new BurnParameters();
                            partBurnParams[part].X = newX;
                            ApplyBurnEffect(part, partBurnParams[part]);
                        }
                    },
                    (updateAction) => { burnParams.OnXChanged += updateAction; },
                    (updateAction) => { burnParams.OnXChanged -= updateAction; },
                    false
                );

                //编辑Top文本
                drawer.DrawButton(
                    -503,
                    () => $"Burn Top: {(string.IsNullOrEmpty(burnParams.Top) ? "<empty>" : burnParams.Top)}",
                    () => "Edit",
                    () => {
                        try
                        {
                            Menu.textInput.Open(
                                "Cancel",
                                "OK",
                                (values) => {
                                    string newTop = (values != null && values.Length > 0) ? values[0] ?? string.Empty : string.Empty;
                                    foreach (var part in allParts) {
                                        if (!partBurnParams.ContainsKey(part))
                                            partBurnParams[part] = new BurnParameters();
                                        partBurnParams[part].Top = newTop;
                                        ApplyBurnEffect(part, partBurnParams[part]);
                                    }
                                },
                                CloseMode.Stack,
                                TextInputMenu.Element("Top (text)", burnParams.Top ?? string.Empty)
                            );
                        }
                        catch { }
                    },
                    () => true,
                    (updateAction) => { burnParams.OnTopChanged += updateAction; },
                    (updateAction) => { burnParams.OnTopChanged -= updateAction; }
                );

                //编辑Bottom文本
                drawer.DrawButton(
                    -504,
                    () => $"Burn Bottom: {(string.IsNullOrEmpty(burnParams.Bottom) ? "<empty>" : burnParams.Bottom)}",
                    () => "Edit",
                    () => {
                        try
                        {
                            Menu.textInput.Open(
                                "Cancel",
                                "OK",
                                (values) => {
                                    string newBottom = (values != null && values.Length > 0) ? values[0] ?? string.Empty : string.Empty;
                                    foreach (var part in allParts) {
                                        if (!partBurnParams.ContainsKey(part))
                                            partBurnParams[part] = new BurnParameters();
                                        partBurnParams[part].Bottom = newBottom;
                                        ApplyBurnEffect(part, partBurnParams[part]);
                                    }
                                },
                                CloseMode.Stack,
                                TextInputMenu.Element("Bottom (text)", burnParams.Bottom ?? string.Empty)
                            );
                        }
                        catch { }
                    },
                    () => true,
                    (updateAction) => { burnParams.OnBottomChanged += updateAction; },
                    (updateAction) => { burnParams.OnBottomChanged -= updateAction; }
                );

                //可视化编辑
                drawer.DrawButton(
                    -505,
                    () => $"Burn Top Visual: {(string.IsNullOrEmpty(burnParams.Top) ? "<empty>" : "ready")}",
                    () => "Visual",
                    () => {
                        Part[] targetParts = (allParts != null && allParts.Length > 0) ? allParts : new Part[] { __instance };
                        VisualEditor.Open(targetParts, burnParams.Top, burnParams.Bottom, burnParams.BurnAngle);
                    },
                    () => true,
                    (updateAction) => { burnParams.OnTopChanged += updateAction; },
                    (updateAction) => { burnParams.OnTopChanged -= updateAction; }
                );
            }
            catch (System.Exception)
            {
            }
        }

        //加载燃烧数据
        private static void LoadSavedBurnData(Part part, BurnParameters burnParams)
        {
            try
            {
                if (part.burnMark != null && part.burnMark.burn != null)
                {
                    burnParams.BurnAngle = part.burnMark.burn.angle;
                    burnParams.BurnIntensity = part.burnMark.burn.intensity;
                    burnParams.X = part.burnMark.burn.x;
                    burnParams.Top = EncodeSurfaces(part.burnMark.burn.topSurfaces);
                    burnParams.Bottom = EncodeSurfaces(part.burnMark.burn.bottomSurfaces);
                    ApplyBurnEffect(part, burnParams);
                }
                else
                {
                    burnParams.BurnAngle = 0f;
                    burnParams.BurnIntensity = 0f;
                    burnParams.X = 0.3f;
                    burnParams.Top = string.Empty;
                    burnParams.Bottom = string.Empty;
                }
            }
            catch (System.Exception)
            {
            }
        }

        //应用燃烧效果
        public static void ApplyBurnEffect(Part part, BurnParameters burnParams)
        {
            try
            {
                //非0时应用燃烧效果
                if (burnParams.BurnAngle == 0f && burnParams.BurnIntensity == 0f)
                {
                    if (part.burnMark != null)
                    {
                        part.burnMark.SetOpacity(0f, true);
                        part.burnMark.burn = null;
                    }
                    return;
                }

                if (part.burnMark == null)
                {
                    part.burnMark = part.gameObject.AddComponent<SFS.Parts.Modules.BurnMark>();
                    part.burnMark.Initialize();
                }

                var save = new BurnMark.BurnSave
                {
                    angle = burnParams.BurnAngle,
                    intensity = burnParams.BurnIntensity,
                    x = burnParams.X,
                    top = NormalizeSurfaceString(burnParams.Top),
                    bottom = NormalizeSurfaceString(burnParams.Bottom)
                };
                part.burnMark.burn = save.FromSave();
                part.burnMark.SetOpacity(1f, true);
                part.burnMark.ApplyEverything();
            }
            catch (System.Exception)
            {
            }
        }

        private static string EncodeSurfaces(global::Line2[] surfaces)
        {
            if (surfaces == null || surfaces.Length == 0) return string.Empty;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(surfaces.Length * 16);
            for (int i = 0; i < surfaces.Length; i++)
            {
                var line = surfaces[i];
                sb.Append(Mathf.RoundToInt(line.start.x * 100f)).Append(',');
                sb.Append(Mathf.RoundToInt(line.start.y * 100f)).Append(',');
                sb.Append(Mathf.RoundToInt(line.end.x * 100f)).Append(',');
                sb.Append(Mathf.RoundToInt(line.end.y * 100f)).Append(',');
            }
            return sb.ToString();
        }

        private static string NormalizeSurfaceString(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            return text.Replace("\n", string.Empty).Replace("\r", string.Empty).Trim();
        }
    }

    //燃烧参数数据
    public class BurnParameters
    {
        private float burnAngle = 0f;
        private float burnIntensity = 0f;
        private float x = 0.3f;
        private string top = "";
        private string bottom = "";

        public System.Action OnBurnAngleChanged;
        public System.Action OnBurnIntensityChanged;
        public System.Action OnXChanged;
        public System.Action OnTopChanged;
        public System.Action OnBottomChanged;

        public float BurnAngle
        {
            get => burnAngle;
            set
            {
                if (burnAngle != value)
                {
                    burnAngle = value;
                    OnBurnAngleChanged?.Invoke();
                }
            }
        }

        public float BurnIntensity
        {
            get => burnIntensity;
            set
            {
                if (burnIntensity != value)
                {
                    burnIntensity = value;
                    OnBurnIntensityChanged?.Invoke();
                }
            }
        }

        public float X
        {
            get => x;
            set
            {
                if (x != value)
                {
                    x = value;
                    OnXChanged?.Invoke();
                }
            }
        }

        public string Top
        {
            get => top;
            set
            {
                top = value ?? string.Empty;
                OnTopChanged?.Invoke();
            }
        }

        public string Bottom
        {
            get => bottom;
            set
            {
                bottom = value ?? string.Empty;
                OnBottomChanged?.Invoke();
            }
        }
    }
}
