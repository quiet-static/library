# Run with PowerShell 7 to check every local link in the generated HTML reference.
$ErrorActionPreference = 'Stop'
$docs = Split-Path $PSScriptRoot
$pages = Get-ChildItem -LiteralPath $docs -Recurse -File -Filter '*.html'
if (!$pages) { throw 'No generated documentation pages were found.' }

$linkPattern = '(?<![\w-])(?:href|src)\s*=\s*(["''])(.*?)\1'
$idPattern = '(?<![\w-])id\s*=\s*(["''])(.*?)\1'
$contents = @{}
$anchors = @{}
foreach ($page in $pages) {
    $html = [regex]::Replace([IO.File]::ReadAllText($page.FullName), '(?is)<script\b[^>]*>.*?</script>', '')
    $contents[$page.FullName] = $html
    $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($match in [regex]::Matches($html, $idPattern)) {
        [void]$ids.Add([Net.WebUtility]::HtmlDecode($match.Groups[2].Value))
    }
    $anchors[$page.FullName] = $ids
}

$linkCount = 0
$broken = foreach ($page in $pages) {
    foreach ($match in [regex]::Matches($contents[$page.FullName], $linkPattern)) {
        $link = [Net.WebUtility]::HtmlDecode($match.Groups[2].Value)
        if ($link -match '^(?:[a-z][a-z\d+.-]*:|//)') { continue }
        $target, $fragment = $link.Split('#', 2)
        $target = $target.Split('?', 2)[0]
        $destination = if ($target) {
            [IO.Path]::GetFullPath([uri]::UnescapeDataString($target), $page.DirectoryName)
        } else { $page.FullName }
        $linkCount++
        if (!(Test-Path -LiteralPath $destination) -or
            ($fragment -and $anchors.ContainsKey($destination) -and
                !$anchors[$destination].Contains([uri]::UnescapeDataString($fragment)))) {
            "$( [IO.Path]::GetRelativePath($docs, $page.FullName) ) -> $link"
        }
    }
}

if ($broken) { throw "Broken local reference links:`n$($broken -join "`n")" }
"Checked $linkCount local links across $($pages.Count) HTML pages."
