using System;
using System.Collections.Generic;

namespace NewDesk.Models;

public enum WallpaperBackgroundMode
{
    Auto,
    Image,
    Solid,
    LinearGradient
}

public enum WallpaperImageFitMode
{
    Cover,
    Contain
}

public class WallpaperState
{
    public string? BuiltInId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? BackgroundImagePath { get; set; }
    public string? BackgroundAssetId { get; set; }
    public WallpaperBackgroundMode BackgroundMode { get; set; } = WallpaperBackgroundMode.Auto;
    public WallpaperImageFitMode BackgroundImageFitMode { get; set; } = WallpaperImageFitMode.Cover;
    public string BackgroundColor1 { get; set; } = "#0F172A";
    public string BackgroundColor2 { get; set; } = "#1E293B";
    public double BackgroundGradientAngle { get; set; } = 135;
    public List<TextElementState> TextElements { get; set; } = new();
    public int RefreshIntervalMinutes { get; set; } = 0; // 0 means disabled
    public double DesignWidth { get; set; } = 1920; // Default fallback
    public double DesignHeight { get; set; } = 1080; // Default fallback
}

public class TextElementState
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = string.Empty;
    public string? DynamicType { get; set; } // "GregorianDate", "LunarDate", "DayOfWeek", "Api", "DataSource", or null/Custom
    public string? DataSourceId { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public double FontSize { get; set; } = 36;
    public string FontFamily { get; set; } = "Microsoft YaHei";
    public string Color { get; set; } = "#FFFFFF";

    public bool Bold { get; set; } = false;
    public bool Italic { get; set; } = false;
    public bool Underline { get; set; } = false;
    public string Alignment { get; set; } = "Left"; // "Left", "Center", "Right"
    public double LayoutWidth { get; set; } = 0; // 0 = fit content; positive values create a stable alignment column
    public int ZIndex { get; set; } = 0;
    public bool IsLocked { get; set; } = false;
    public bool IsVisible { get; set; } = true;

    // Advanced Visual Effects
    public bool ShadowEnabled { get; set; } = false;
    public string ShadowColor { get; set; } = "#000000";
    public double ShadowOpacity { get; set; } = 0.5;
    public double ShadowBlur { get; set; } = 5;
    public double ShadowOffsetX { get; set; } = 2;
    public double ShadowOffsetY { get; set; } = 2;

    public bool StrokeEnabled { get; set; } = false;
    public string StrokeColor { get; set; } = "#000000";
    public double StrokeThickness { get; set; } = 2;

    public bool BackgroundEnabled { get; set; } = false;
    public string BackgroundColor { get; set; } = "#000000";
    public double BackgroundOpacity { get; set; } = 0.5;
    public double BackgroundPadding { get; set; } = 8;
    public double BackgroundCornerRadius { get; set; } = 4;

    // Properties for API-driven text
    public string? ApiUrl { get; set; }
    public string? ApiRegex { get; set; }
    public string? ApiFormatting { get; set; }
    public string? ApiTransformScript { get; set; }
    public string? ApiPrefix { get; set; }
    public string? ApiSuffix { get; set; }
    public string? DateFormat { get; set; }

    public TextElementState Clone()
    {
        return new TextElementState
        {
            Id = Guid.NewGuid(),
            Text = this.Text,
            DynamicType = this.DynamicType,
            DataSourceId = this.DataSourceId,
            X = this.X + 20,
            Y = this.Y + 20,
            FontSize = this.FontSize,
            FontFamily = this.FontFamily,
            Color = this.Color,
            Bold = this.Bold,
            Italic = this.Italic,
            Underline = this.Underline,
            Alignment = this.Alignment,
            LayoutWidth = this.LayoutWidth,
            ZIndex = this.ZIndex + 1,
            IsLocked = this.IsLocked,
            IsVisible = this.IsVisible,
            ShadowEnabled = this.ShadowEnabled,
            ShadowColor = this.ShadowColor,
            ShadowOpacity = this.ShadowOpacity,
            ShadowBlur = this.ShadowBlur,
            ShadowOffsetX = this.ShadowOffsetX,
            ShadowOffsetY = this.ShadowOffsetY,
            StrokeEnabled = this.StrokeEnabled,
            StrokeColor = this.StrokeColor,
            StrokeThickness = this.StrokeThickness,
            BackgroundEnabled = this.BackgroundEnabled,
            BackgroundColor = this.BackgroundColor,
            BackgroundOpacity = this.BackgroundOpacity,
            BackgroundPadding = this.BackgroundPadding,
            BackgroundCornerRadius = this.BackgroundCornerRadius,
            ApiUrl = this.ApiUrl,
            ApiRegex = this.ApiRegex,
            ApiFormatting = this.ApiFormatting,
            ApiTransformScript = this.ApiTransformScript,
            ApiPrefix = this.ApiPrefix,
            ApiSuffix = this.ApiSuffix,
            DateFormat = this.DateFormat
        };
    }
}
