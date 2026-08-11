param(
    [switch]$ExtractOnly
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$outputDirectory = Join-Path $projectRoot 'Resources\Localization'
[System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null

$sources = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
$han = '[\u3400-\u9fff]'
$ignoredDirectories = @('\bin\', '\obj\', '\.git\', '\.codex-build\', '\NewDesk.Tests\')
$files = Get-ChildItem $projectRoot -Recurse -File | Where-Object {
    $candidatePath = $_.FullName
    ($_.Extension -eq '.xaml' -or $_.Extension -eq '.cs') -and
    -not ($ignoredDirectories | Where-Object { $candidatePath.Contains($_) })
}

function Add-Source([string]$value) {
    if ([string]::IsNullOrWhiteSpace($value) -or $value.Length -gt 1200 -or $value -notmatch $han) { return }
    $normalized = $value.Replace('\r\n', "`n").Replace('\n', "`n").Replace('\t', "`t").Replace('\"', '"').Replace('\\', '\')
    $normalized = [System.Net.WebUtility]::HtmlDecode($normalized).Trim()
    if ($normalized.Length -gt 0) { [void]$sources.Add($normalized) }
}

foreach ($file in $files) {
    $content = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
    if ($file.Extension -eq '.xaml') {
        foreach ($match in [regex]::Matches($content, '="([^"\r\n]*[\u3400-\u9fff][^"\r\n]*)"')) {
            Add-Source $match.Groups[1].Value
        }
        foreach ($match in [regex]::Matches($content, "StringFormat='\{\}([^']*[\u3400-\u9fff][^']*)'")) {
            Add-Source ([regex]::Replace($match.Groups[1].Value, '\{(\d+)(?::[^}]+)?\}', '{$1}'))
        }
        foreach ($match in [regex]::Matches($content, 'TargetNullValue=([^,}\r\n]*[\u3400-\u9fff][^,}\r\n]*)')) {
            Add-Source $match.Groups[1].Value
        }
        continue
    }

    foreach ($match in [regex]::Matches($content, '\$"((?:\\.|[^"\\])*)"')) {
        $index = 0
        $template = [regex]::Replace($match.Groups[1].Value, '\{[^{}\r\n]+\}', {
            param($placeholder)
            $result = '{' + $script:index + '}'
            $script:index++
            return $result
        })
        Add-Source $template
    }
    foreach ($match in [regex]::Matches($content, '(?<!\$)"((?:\\.|[^"\\])*)"')) {
        Add-Source $match.Groups[1].Value
    }
}

$orderedSources = @($sources | Sort-Object)
Write-Output "Extracted $($orderedSources.Count) unique localizable strings."
if ($ExtractOnly) {
    $orderedSources | Select-Object -First 80
    exit 0
}

$languages = [ordered]@{
    'zh-CN' = 'zh-CN'
    'zh-TW' = 'zh-TW'
    'en-US' = 'en'
    'ja-JP' = 'ja'
    'ko-KR' = 'ko'
    'fr-FR' = 'fr'
    'de-DE' = 'de'
    'es-ES' = 'es'
}

function Protect-Placeholders([string]$text) {
    return [regex]::Replace($text, '\{(\d+)\}', '__ND_PH_$1__')
}

function Restore-Placeholders([string]$text) {
    return [regex]::Replace($text, '__ND_PH_(\d+)__', '{$1}')
}

function Translate-Batch([string[]]$items, [string]$targetLanguage) {
    if ($targetLanguage -eq 'zh-CN') { return $items }
    $separator = "`n[[[NDSEP]]]`n"
    $query = ($items | ForEach-Object { Protect-Placeholders $_ }) -join $separator
    $uri = 'https://translate.googleapis.com/translate_a/single?client=gtx&sl=zh-CN&tl=' +
        [uri]::EscapeDataString($targetLanguage) + '&dt=t&q=' + [uri]::EscapeDataString($query)
    for ($attempt = 1; $attempt -le 4; $attempt++) {
        try {
            $response = Invoke-RestMethod -Uri $uri -TimeoutSec 45
            $translated = (($response[0] | ForEach-Object { $_[0] }) -join '')
            $parts = [regex]::Split($translated, '\s*\[\[\[NDSEP\]\]\]\s*')
            if ($parts.Count -ne $items.Count) { throw "Separator count mismatch ($($parts.Count)/$($items.Count))." }
            return @($parts | ForEach-Object { (Restore-Placeholders $_).Trim() })
        }
        catch {
            if ($attempt -eq 4) { throw }
            Start-Sleep -Milliseconds (400 * $attempt)
        }
    }
}

foreach ($language in $languages.GetEnumerator()) {
    $catalog = [ordered]@{}
    $existingPath = Join-Path $outputDirectory "strings.$($language.Key).json"
    $existing = @{}
    if (Test-Path $existingPath) {
        $existingObject = Get-Content $existingPath -Raw -Encoding utf8 | ConvertFrom-Json
        foreach ($property in $existingObject.PSObject.Properties) {
            $sourcePlaceholders = ([regex]::Matches($property.Name, '\{\d+\}') | ForEach-Object Value) -join '|'
            $targetPlaceholders = ([regex]::Matches([string]$property.Value, '\{\d+\}') | ForEach-Object Value) -join '|'
            if ($sourcePlaceholders -eq $targetPlaceholders) { $existing[$property.Name] = [string]$property.Value }
        }
    }
    foreach ($source in $orderedSources) {
        if ($existing.ContainsKey($source)) { $catalog[$source] = $existing[$source] }
    }
    $missingSources = @($orderedSources | Where-Object { -not $existing.ContainsKey($_) })
    $batches = [System.Collections.Generic.List[object]]::new()
    $current = [System.Collections.Generic.List[string]]::new()
    $length = 0
    foreach ($source in $missingSources) {
        if ($current.Count -gt 0 -and ($length + $source.Length -gt 3200 -or $current.Count -ge 24)) {
            $batches.Add($current.ToArray())
            $current = [System.Collections.Generic.List[string]]::new()
            $length = 0
        }
        $current.Add($source)
        $length += $source.Length
    }
    if ($current.Count -gt 0) { $batches.Add($current.ToArray()) }

    $completed = 0
    foreach ($batch in $batches) {
        $translated = @(Translate-Batch $batch $language.Value)
        for ($i = 0; $i -lt $batch.Count; $i++) { $catalog[$batch[$i]] = $translated[$i] }
        $completed += $batch.Count
        Write-Output "$($language.Key): $completed/$($missingSources.Count) new strings"
    }
    $translations = $catalog
    $catalog = [ordered]@{}
    foreach ($source in $orderedSources) {
        $catalog[$source] = $translations[$source]
    }
    $json = $catalog | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText(
        (Join-Path $outputDirectory "strings.$($language.Key).json"),
        $json,
        [System.Text.UTF8Encoding]::new($false))
}
