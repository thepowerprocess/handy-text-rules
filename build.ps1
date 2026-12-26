# Compiles TextRules.cs, tests it, and installs it into Handy's hooks folder as "transcription".
# Only needed after changing the code; edits to rules.txt apply without it.
# Run: powershell -ExecutionPolicy Bypass -File .\build.ps1
# Portable Handy: add -HooksDir with the path to the hooks folder in its data folder.
param([string]$HooksDir = (Join-Path $env:APPDATA 'com.pais.handy\hooks'))
$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$buildDir = Join-Path $env:TEMP 'handy-text-rules'
$built = Join-Path $buildDir 'transcription.exe'
$hook = Join-Path $HooksDir 'transcription'
$installedRules = Join-Path $HooksDir 'rules.txt'
$sourceRules = Join-Path $PSScriptRoot 'rules.txt'
$testRulesFile = Join-Path $buildDir 'rules.txt'

New-Item -ItemType Directory -Force -Path $buildDir | Out-Null
# winexe: no console window flashes when Handy launches the hook.
& $compiler /nologo /optimize+ /target:winexe "/out:$built" (Join-Path $PSScriptRoot 'TextRules.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }

# Launches the file the way Handy does (CreateProcess with UTF-8 pipes).
function Invoke-Hook([string]$path, [string]$text) {
    $info = New-Object System.Diagnostics.ProcessStartInfo $path
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.StandardOutputEncoding = New-Object System.Text.UTF8Encoding $false

    $process = [System.Diagnostics.Process]::Start($info)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($text)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.BaseStream.Close()
    $output = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Hook exited with code $($process.ExitCode)." }
    return $output
}

$accented = "caf$([char]0x00E9)"
$cases = @(
    @('Hello period How are you question mark', 'Hello. How are you?'),
    @('Hello, period, how are you, question mark?', 'Hello. How are you?'),
    @('This is a test, colon, colon, period', 'This is a test::.'),
    @('Here is a list: colon things, comma trained, comma wonderful, period.', 'Here is a list: things, trained, wonderful.'),
    @('The answer is colon five', 'The answer is: five'),
    @('It works Exclamation Point', 'It works!'),
    @('First semi colon second full stop', 'First; second.'),
    @('He said comma open quote hi period close quote', 'He said, "hi."'),
    @('See this open parenthesis the old one, close parenthesis, period', 'See this (the old one).'),
    @('Dear Bob, new line. thanks for this.', "Dear Bob,`nThanks for this."),
    @('First period new paragraph second', "First.`n`nSecond"),
    @('Done period new line', "Done.`n`n"),
    @('Remove the comma from a comma-separated list, periodically', 'Remove the comma from a comma-separated list, periodically'),
    @('That was a difficult literal period in my life period', 'That was a difficult period in my life.'),
    @("$accented comma please", "$accented, please"),
    @('C colon backward slash temp forward slash notes backslash today', 'C:\temp/notes\today'),
    @('and slash or, well hyphen known', 'and/or, well-known'),
    @('Wait ellipsis use and slash or', 'Wait... use and/or'),
    @('yes, dash, no', 'yes - no'),
    @('x equals sign y', 'x= y'),
    @('see open bracket open bracket one close bracket close bracket', 'see [[one]]'),
    @('one tilde two', 'one tilde two'),
    @('Carrot cake, the carrot. carrots stay period', 'Apple cake, the apple. carrots stay.'),
    @('one green-bean period carrot', 'one pea. Apple'),
    @('My phone rang', 'iPhone rang'),
    @('wait karma really', 'wait, really'),
    @('alpha test', 'charlie test'),
    @('kiwi mango', 'lemon kiwi'),
    @('done period open quote hi close quote', 'done. "Hi"'),
    @('keep start aside drop this. end aside going', 'keep going'),
    @('it costs 5 dollars period', 'it costs $5.'),
    @('foobar', 'bazbar'),
    @('xmarker here', '[tag] here'),
    @('', '')
)

$script:total = 0
$script:failures = 0
function Test-Cases($testCases) {
    foreach ($case in $testCases) {
        $script:total++
        $actual = Invoke-Hook $built $case[0]
        if ($actual -cne $case[1]) {
            $script:failures++
            Write-Host "FAIL: '$($case[0])'`n  expected: '$($case[1])'`n  actual:   '$actual'"
        }
    }
}

# Sample rules for the tests only, so editing your own rules.txt can't break a build.
Set-Content $testRulesFile -Encoding UTF8 -Value @'
[replace]
carrot = apple
green bean = pea
my phone = iPhone
karma = comma
alpha = bravo
kiwi = lemon
mango = kiwi
[replace]
bravo = charlie
[attach]
period, full stop = .
comma = ,
semicolon, semi colon = ;
colon = :
question mark = ?
exclamation mark, exclamation point = !
ellipsis = ...
equals sign = =
this line has no equals sign
[open]
open parenthesis = (
open quote = "
open bracket = [
[close]
close parenthesis = )
close quote = "
close bracket = ]
[join]
backward slash, backslash = \\
slash, forward slash = /
hyphen = -
dash = \s-\s
[break]
new line = \n
new paragraph = \n\n
[regex]
[ \t]*\bstart aside\b.*?\bend aside\b[.,]? =>
(\d+) dollars => $$$1
foo(?=bar) => baz
[x]marker => [tag]
( => an invalid pattern is skipped
[unknown section]
tilde = ~
'@
Test-Cases $cases

# Edits apply on the next run without rebuilding, and nothing else is built in.
Set-Content $testRulesFile -Encoding UTF8 -Value "[attach]`ncomma = ;"
Test-Cases @(, @('one comma two period', 'one; two period'))
Remove-Item $testRulesFile
Test-Cases @(, @('hello comma world period', 'hello comma world period'))

if ($script:failures) { throw "$script:failures of $script:total tests failed; the installed hook was not changed." }
Write-Host "All $script:total tests passed."

New-Item -ItemType Directory -Force -Path $HooksDir | Out-Null

# Handy runs "transcription", but Windows launching prefers a "transcription.exe" next to it.
if (Test-Path "$hook.exe") { throw "Rename or move '$hook.exe' first; it would run instead of the new hook." }

Copy-Item $built $hook -Force
if ((Get-FileHash $hook).Hash -ne (Get-FileHash $built).Hash) { throw "Installed file does not match the tested build: $hook" }
Write-Host "Installed: $hook"

# Never overwrite rules that are already there; they may have been customized.
if (-not (Test-Path $installedRules)) {
    if (Test-Path $sourceRules) {
        Copy-Item $sourceRules $installedRules
        Write-Host "Installed: $installedRules"
    } else {
        Write-Warning "No rules.txt found. Nothing will be replaced until you add one to $HooksDir"
    }
}
