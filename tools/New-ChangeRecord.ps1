# Siradaki degisiklik kodunu acar: docs/changes/NNNN-*.doc ve docs/history.txt satiri.
param(
    [string]$Title = "",
    [string]$Body = "",
    [string]$BodyFile = "",
    [string]$RecordFile = "",
    [string]$ProjectRoot = "",
    [string]$Date = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-Utf8Text([string]$Path) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $enc = New-Object System.Text.UTF8Encoding $false
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        return $enc.GetString($bytes, 3, $bytes.Length - 3)
    }
    return $enc.GetString($bytes)
}

function Get-Slug([string]$Text) {
    $t = $Text
    $t = $t.Replace([string][char]0x00C7, "c").Replace([string][char]0x00E7, "c")
    $t = $t.Replace([string][char]0x011E, "g").Replace([string][char]0x011F, "g")
    $t = $t.Replace([string][char]0x0130, "i").Replace([string][char]0x0049, "i").Replace([string][char]0x0131, "i")
    $t = $t.Replace([string][char]0x00D6, "o").Replace([string][char]0x00F6, "o")
    $t = $t.Replace([string][char]0x015E, "s").Replace([string][char]0x015F, "s")
    $t = $t.Replace([string][char]0x00DC, "u").Replace([string][char]0x00FC, "u")
    $t = $t.ToLowerInvariant() -replace "[^a-z0-9]+", "-"
    $t = $t.Trim("-")
    if ($t.Length -gt 48) { $t = $t.Substring(0, 48).Trim("-") }
    if ([string]::IsNullOrWhiteSpace($t)) { return "islem" }
    return $t
}

function Save-AsWordDoc([string]$DocxPath, [string]$DocPath) {
    $started = $false
    try {
        $word = [Runtime.InteropServices.Marshal]::GetActiveObject("Word.Application")
    } catch {
        $word = New-Object -ComObject Word.Application
        $word.Visible = $false
        $started = $true
    }
    $previousAlerts = $word.DisplayAlerts
    $word.DisplayAlerts = 0
    $fmt = 0
    $document = $word.Documents.Open($DocxPath)
    try {
        $document.SaveAs([ref]$DocPath, [ref]$fmt)
    } finally {
        $document.Close($false)
        $word.DisplayAlerts = $previousAlerts
        if ($started) { $word.Quit() }
    }
}

function Xml-Escape([string]$Text) {
    if ($null -eq $Text) { return "" }
    return ($Text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"))
}

function Add-ZipText($Archive, [string]$Name, [string]$Text) {
    $entry = $Archive.CreateEntry($Name, [System.IO.Compression.CompressionLevel]::Optimal)
    $stream = $entry.Open()
    try {
        $writer = New-Object System.IO.StreamWriter($stream, (New-Object System.Text.UTF8Encoding $false), 1024, $true)
        $writer.Write($Text)
        $writer.Flush()
        $writer.Dispose()
    } finally {
        $stream.Dispose()
    }
}

if ([string]::IsNullOrWhiteSpace($ProjectRoot)) {
    $ProjectRoot = Split-Path -Parent $PSScriptRoot
}
$ProjectRoot = [System.IO.Path]::GetFullPath($ProjectRoot)

if (-not [string]::IsNullOrWhiteSpace($RecordFile)) {
    $raw = (Get-Utf8Text $RecordFile) -replace "\r\n", "`n" -replace "`r", "`n"
    $splitAt = $raw.IndexOf("`n")
    if ($splitAt -lt 0) {
        $Title = $raw.Trim()
        $Body = ""
    } else {
        $Title = $raw.Substring(0, $splitAt).Trim()
        $Body = $raw.Substring($splitAt + 1).Trim()
    }
} elseif (-not [string]::IsNullOrWhiteSpace($BodyFile)) {
    $Body = (Get-Utf8Text $BodyFile).Trim()
}

if ([string]::IsNullOrWhiteSpace($Title)) { throw "Baslik gerekli." }
if ([string]::IsNullOrWhiteSpace($Body)) { throw "Govde gerekli." }

$changesDir = Join-Path $ProjectRoot "docs\changes"
$historyPath = Join-Path $ProjectRoot "docs\history.txt"
New-Item -ItemType Directory -Force -Path $changesDir | Out-Null

$max = 0
Get-ChildItem -Path $changesDir -File -ErrorAction SilentlyContinue | ForEach-Object {
    if ($_.Name -match "^(\d{4})") {
        $n = [int]$Matches[1]
        if ($n -gt $max) { $max = $n }
    }
}
if (Test-Path $historyPath) {
    foreach ($line in [System.IO.File]::ReadAllLines($historyPath)) {
        if ($line -match "^(\d{4})\b") {
            $n = [int]$Matches[1]
            if ($n -gt $max) { $max = $n }
        }
    }
}

$code = ($max + 1).ToString("0000")
if ([string]::IsNullOrWhiteSpace($Date)) {
    $date = Get-Date -Format "yyyy-MM-dd"
} else {
    if ($Date -notmatch "^\d{4}-\d{2}-\d{2}$") { throw "Tarih yyyy-MM-dd olmali." }
    $date = $Date
}
$slug = Get-Slug $Title
$fileName = "$code-$slug.doc"
$fullPath = Join-Path $changesDir $fileName
$relative = "docs/changes/$fileName"
$docxPath = Join-Path ([System.IO.Path]::GetTempPath()) ("bmm-" + [guid]::NewGuid().ToString("N") + ".docx")
if (Test-Path $fullPath) { throw "Belge zaten var: $relative" }

$paragraphs = New-Object System.Collections.Generic.List[string]
$paragraphs.Add($Title) | Out-Null
$paragraphs.Add("Kod: $code") | Out-Null
$paragraphs.Add("Tarih: $date") | Out-Null
$paragraphs.Add("") | Out-Null
foreach ($part in ($Body -split "\r?\n")) { $paragraphs.Add($part) | Out-Null }

$sb = New-Object System.Text.StringBuilder
[void]$sb.Append('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>')
[void]$sb.Append('<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">')
[void]$sb.Append("<w:body>")
$first = $true
foreach ($part in $paragraphs) {
    if ($first) {
        [void]$sb.Append('<w:p><w:r><w:rPr><w:b/><w:sz w:val="32"/></w:rPr><w:t xml:space="preserve">')
        [void]$sb.Append((Xml-Escape $part))
        [void]$sb.Append("</w:t></w:r></w:p>")
        $first = $false
        continue
    }
    [void]$sb.Append("<w:p><w:r><w:t xml:space=`"preserve`">")
    [void]$sb.Append((Xml-Escape $part))
    [void]$sb.Append("</w:t></w:r></w:p>")
}
[void]$sb.Append('<w:sectPr><w:pgSz w:w="11906" w:h="16838"/>')
[void]$sb.Append('<w:pgMar w:top="1134" w:right="1134" w:bottom="1134" w:left="1134"/></w:sectPr>')
[void]$sb.Append("</w:body></w:document>")

$contentTypes = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
  <Default Extension="xml" ContentType="application/xml"/>
  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
</Types>
'@
$rels = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
</Relationships>
'@

$archive = [System.IO.Compression.ZipFile]::Open($docxPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Add-ZipText $archive "[Content_Types].xml" $contentTypes.Trim()
    Add-ZipText $archive "_rels/.rels" $rels.Trim()
    Add-ZipText $archive "word/document.xml" $sb.ToString()
} catch {
    $archive.Dispose()
    if (Test-Path $docxPath) { Remove-Item $docxPath -Force }
    throw
}
$archive.Dispose()
try {
    Save-AsWordDoc $docxPath $fullPath
} catch {
    if (Test-Path $fullPath) { Remove-Item $fullPath -Force }
    throw
} finally {
    if (Test-Path $docxPath) { Remove-Item $docxPath -Force }
}

$utf8Bom = New-Object System.Text.UTF8Encoding $true
$utf8 = New-Object System.Text.UTF8Encoding $false
if (-not (Test-Path $historyPath)) {
    [System.IO.File]::WriteAllText($historyPath, "Kod   Tarih       İşlem  Belge`r`n", $utf8Bom)
}
$historyLine = "$code  $date  $Title  $relative"
[System.IO.File]::AppendAllText($historyPath, $historyLine + "`r`n", $utf8)
Write-Output $historyLine
