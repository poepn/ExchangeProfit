using ExchangeProfit;
using ExileCore;
using ExileCore.PoEMemory;
using ExileCore.PoEMemory.Elements;
using ExileCore.PoEMemory.MemoryObjects;
using ImGuiNET;
using SharpDX;
using System;
using System.Collections.Generic;
using System.Linq;
using Vector2 = System.Numerics.Vector2;

namespace ExchangeProfit;

public class Test : BaseSettingsPlugin<ExchangeProfitSettings>
{
    private Dictionary<string, (float rate, DateTime time)> priceMap = new();
    private HashSet<string> discoveredItems = new HashSet<string>();
    private const string DIV = "Divine Orb";
    private const string CHAOS = "Chaos Orb";
    private float baseDivChaosRate = 0;
    private DateTime baseDivChaosTime = DateTime.MinValue;
    private Dictionary<string, float> _divRateSides = new();

    public override bool Initialise() => true;
    public override void AreaChange(AreaInstance area) { }
    public override Job Tick() => null;

    public override void Render()
    {
        var exchangePanel = GameController.IngameState.IngameUi.CurrencyExchangePanel;
        if (exchangePanel == null || !exchangePanel.IsVisible) return;
        if (exchangePanel.Children.Count < 15) return;

        try
        {
            string nameWant = exchangePanel.Children[7]?.Children[0]?.Text;
            string nameHave = exchangePanel.Children[10]?.Children[0]?.Text;
            if (string.IsNullOrEmpty(nameWant) || string.IsNullOrEmpty(nameHave)) return;

            var ratioElem = exchangePanel.Children[14];
            string rawText = ratioElem?.TextNoTags ?? "";
            float valLeft = 0, valRight = 0;

            if (rawText.Contains(":"))
            {
                var parts = rawText.Split(':');
                if (parts.Length >= 2)
                {
                    var mL = System.Text.RegularExpressions.Regex.Match(parts[0], @"[\d\.]+");
                    var mR = System.Text.RegularExpressions.Regex.Match(parts[1], @"[\d\.]+");
                    if (mL.Success) float.TryParse(mL.Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out valLeft);
                    if (mR.Success) float.TryParse(mR.Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out valRight);
                }
            }

            float currentRate = (valLeft > 0) ? valRight / valLeft : 0;

            if (currentRate > 0)
            {
                var now = DateTime.Now;

                string keyFwd = $"{nameWant}->{nameHave}";
                priceMap[keyFwd] = (currentRate, now);

                string keyRev = $"{nameHave}->{nameWant}";
                priceMap[keyRev] = (1f / currentRate, now);

                bool isDiv = nameWant.Contains("Divine") || nameHave.Contains("Divine");
                bool isChaos = nameWant.Contains("Chaos") || nameHave.Contains("Chaos");

                if (isDiv && isChaos)
                {
                    float rateAsDiv;

                    if (nameWant.Contains("Divine"))
                        rateAsDiv = currentRate;
                    else
                        rateAsDiv = 1f / currentRate;

                    string sideKey = nameWant.Contains("Divine") ? "div_sell" : "div_buy";
                    _divRateSides[sideKey] = rateAsDiv;

                    if (_divRateSides.ContainsKey("div_sell") && _divRateSides.ContainsKey("div_buy"))
                        baseDivChaosRate = (_divRateSides["div_sell"] + _divRateSides["div_buy"]) / 2f;
                    else
                        baseDivChaosRate = rateAsDiv;

                    baseDivChaosTime = DateTime.Now;
                }

                if (!nameWant.Contains("Divine") && !nameWant.Contains("Chaos")) discoveredItems.Add(nameWant);
                if (!nameHave.Contains("Divine") && !nameHave.Contains("Chaos")) discoveredItems.Add(nameHave);
            }

            if (ImGui.Begin("Report bug here:discord.gg/6tmWVPeJqK "))
            {
                if (ImGui.Button("Reset"))
                {
                    priceMap.Clear();
                    discoveredItems.Clear();
                    _divRateSides.Clear();
                    baseDivChaosRate = 0;

                }

                double baseAge = (DateTime.Now - baseDivChaosTime).TotalSeconds;
                var baseColor = baseAge > 60
                    ? new System.Numerics.Vector4(1, 0.4f, 0, 1)
                    : new System.Numerics.Vector4(0, 1, 0.4f, 1);
                ImGui.SameLine();
                ImGui.TextColored(baseColor,
                    baseDivChaosRate > 0
                        ? $" | 1 Divine = {baseDivChaosRate:F1} Chaos  ({baseAge:F0}s ago)"
                        : " | Div/Chaos Rate: None (Check First Div/Chaos)");

                if (ImGui.BeginTable("ProfitTable", 5,
                    ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
                {
                    ImGui.TableSetupColumn("Currency");
                    ImGui.TableSetupColumn("Buy");
                    ImGui.TableSetupColumn("Sell");
                    ImGui.TableSetupColumn("Profit (Chaos)");
                    ImGui.TableSetupColumn("Last Update");
                    ImGui.TableHeadersRow();

                    foreach (var item in discoveredItems.OrderBy(x => GetPairAge(x)))
                    {
                        float d2i = GetRate(DIV, item);
                        float i2c = GetRate(item, CHAOS);
                        float c2i = GetRate(CHAOS, item);
                        float i2d = GetRate(item, DIV);

                        float profit1 = 0;
                        bool canCalc1 = d2i > 0 && i2c > 0 && baseDivChaosRate > 0;
                        if (canCalc1)
                            profit1 = (d2i * i2c) - baseDivChaosRate;

                        float profit2 = 0;
                        bool canCalc2 = c2i > 0 && i2d > 0 && baseDivChaosRate > 0;
                        if (canCalc2)
                        {
                            float chaosIn = baseDivChaosRate;
                            float itemsBought = chaosIn * c2i;
                            float divsGained = itemsBought * i2d;
                            float chaosOut = divsGained * baseDivChaosRate;
                            profit2 = chaosOut - chaosIn;
                        }

                        bool useDir2 = canCalc2 && profit2 > profit1;
                        float bestProfit = useDir2 ? profit2 : profit1;
                        bool hasProfit = bestProfit > 0;

                        ImGui.TableNextRow();

                        ImGui.TableSetColumnIndex(0);
                        ImGui.Text(item);

                        ImGui.TableSetColumnIndex(1);
                        if (useDir2)
                        {
                            string k = $"{CHAOS}->{item}";
                            if (priceMap.TryGetValue(k, out var ec))
                            {
                                double age = (DateTime.Now - ec.time).TotalSeconds;
                                string label = hasProfit ? $"{FormatRate(ec.rate)} (buy C)" : FormatRate(ec.rate);
                                ImGui.TextColored(GetAgeColor(age), label);
                            }
                            else ImGui.TextDisabled("-");
                        }
                        else
                        {
                            string k = $"{DIV}->{item}";
                            if (priceMap.TryGetValue(k, out var ed))
                            {
                                double age = (DateTime.Now - ed.time).TotalSeconds;
                                string label = hasProfit ? $"{FormatRate(ed.rate)} (buy D)" : FormatRate(ed.rate);
                                ImGui.TextColored(GetAgeColor(age), label);
                            }
                            else ImGui.TextDisabled("-");
                        }

                        ImGui.TableSetColumnIndex(2);
                        if (useDir2)
                        {
                            string k = $"{item}->{DIV}";
                            if (priceMap.TryGetValue(k, out var ed))
                            {
                                double age = (DateTime.Now - ed.time).TotalSeconds;
                                string label = hasProfit ? $"{FormatRate(ed.rate)} (sell D)" : FormatRate(ed.rate);
                                ImGui.TextColored(GetAgeColor(age), label);
                            }
                            else ImGui.TextDisabled("-");
                        }
                        else
                        {
                            string k = $"{item}->{CHAOS}";
                            if (priceMap.TryGetValue(k, out var ec))
                            {
                                double age = (DateTime.Now - ec.time).TotalSeconds;
                                string label = hasProfit ? $"{FormatRate(ec.rate)} (sell C)" : FormatRate(ec.rate);
                                ImGui.TextColored(GetAgeColor(age), label);
                            }
                            else ImGui.TextDisabled("-");
                        }

                        ImGui.TableSetColumnIndex(3);
                        if (canCalc1 || canCalc2)
                        {
                            var col = hasProfit
                                ? new System.Numerics.Vector4(0, 1, 0, 1)
                                : new System.Numerics.Vector4(1, 0.3f, 0.3f, 1);
                            //string direction = useDir2 ? "Chaos->Item->Div" : "Div->Item->Chaos";
                            ImGui.TextColored(col, $"{bestProfit:+0.#;-0.#;0}");
                        }
                        else ImGui.TextDisabled("...");

                        ImGui.TableSetColumnIndex(4);
                        double pairAge = GetPairAge(item);
                        if (pairAge < 9999)
                        {
                            ImGui.TextColored(GetAgeColor(pairAge), $"{pairAge:F0}s");
                        }
                        else ImGui.TextDisabled("-");
                    }

                    ImGui.EndTable();
                }
                ImGui.End();
            }
        }
        catch {}
    }

    private System.Numerics.Vector4 GetAgeColor(double ageSeconds)
    {
        if (ageSeconds > 120) return new System.Numerics.Vector4(1, 0.3f, 0.3f, 1);
        if (ageSeconds > 60) return new System.Numerics.Vector4(1, 0.75f, 0, 1);
        return new System.Numerics.Vector4(0.85f, 0.85f, 0.85f, 1);
    }

    private void RenderRateCell(string want, string have)
    {
        string key = $"{want}->{have}";
        if (priceMap.TryGetValue(key, out var entry))
        {
            double age = (DateTime.Now - entry.time).TotalSeconds;
            var col = age > 120
                ? new System.Numerics.Vector4(1, 0.3f, 0.3f, 1)
                : age > 60
                    ? new System.Numerics.Vector4(1, 0.75f, 0, 1)
                    : new System.Numerics.Vector4(0.85f, 0.85f, 0.85f, 1);
            ImGui.TextColored(col, $"1:{entry.rate:F1}");
        }
        else ImGui.TextDisabled("-");
    }

    private float GetRate(string want, string have)
    {
        string key = $"{want}->{have}";
        return priceMap.TryGetValue(key, out var e) ? e.rate : 0;
    }

    private double GetPairAge(string item)
    {
        double age = 9999;
        string k1 = $"{DIV}->{item}";
        string k2 = $"{item}->{CHAOS}";
        if (priceMap.TryGetValue(k1, out var e1))
            age = Math.Min(age, (DateTime.Now - e1.time).TotalSeconds);
        if (priceMap.TryGetValue(k2, out var e2))
            age = Math.Min(age, (DateTime.Now - e2.time).TotalSeconds);
        return age;
    }

    private string FormatRate(float rate)
    {
        if (rate <= 0) return "-";

        if (rate >= 1f)
            return $"1 : {rate:F1}";
        else
            return $"{1f / rate:F1} : 1";
    }

    public override void EntityAdded(Entity entity) { }
}