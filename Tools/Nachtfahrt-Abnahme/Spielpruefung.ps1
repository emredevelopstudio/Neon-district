param(
    [Parameter(Mandatory)][string]$Build,
    [Parameter(Mandatory)][string]$Ausgabe,
    [ValidateSet('Finale','Kapitel','Treffen')][string]$Gruppe = 'Finale',
    [ValidateSet('1920x1080','1280x720')][string]$Aufloesung = '1920x1080',
    [string[]]$Nur,
    [string]$Anschlussstand
)

$ErrorActionPreference = 'Stop'
$projekt = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$exe = (Resolve-Path -LiteralPath $Build).Path
$quittung = Get-Content -Raw -LiteralPath (Join-Path (Split-Path -Parent $exe) 'Build-Ergebnis.json') | ConvertFrom-Json
if ($quittung.result -ne 'Succeeded' -or $quittung.errors -ne 0 -or
    (Get-FileHash -LiteralPath $exe).Hash -ne $quittung.exeSha256) {
    throw 'Die Windows-EXE stimmt nicht mit der erfolgreichen Unity-Bauquittung überein.'
}
$qa = Join-Path $env:TEMP 'DefaultCompany/NeonDistrictUnity/CareerQA'
$stufen = Join-Path $projekt 'Projektmaterial/Kapitel3-Szene'
$start = Join-Path $projekt 'Tools/Kapitel3-Fahrtest/Start-Pruefplayer.ps1'
$root = [IO.Path]::GetFullPath($Ausgabe)
$breite,$hoehe = $Aufloesung.Split('x')
[IO.Directory]::CreateDirectory($root) | Out-Null

function Anschluss([string]$id) {
    Join-Path $qa "$id/save.json"
}

# Anschlussstände aus früheren isolierten Spielproben. Jeder Lauf lädt den
# bezeichneten Stand regulär. Wege zwischen den einzelnen Läufen zählen nicht.
$faelle = switch ($Gruppe) {
    'Finale' {
        @{ Name='08-Fuenf-Wagen'; Stand=(Anschluss '1e7596374d7049d1b29fb371d5db3769'); Optionen='-night-actions 8' }
        @{ Name='08-Vier-Wagen-Supra'; Stand=(Anschluss '36d207eec6a6442983b43a50eb7ba290'); Optionen='-night-actions 7' }
        @{ Name='08-Letzter-Halt-Fussweg'; Stand=(Anschluss '56a12d5166824897aad1061fbda959d6'); Optionen='-night-actions 3 -chapter3-road-assistance'; Pruefklasse='NeonKonvoiPruefung' }
        @{ Name='09-Epilog-Nach-Ankunft'; Stand=(Anschluss '0efad80b038549b788fd4f76af09e76e'); Optionen='-night-free-world'; Pruefklasse='NeonEpilogFoto' }
    }
    'Kapitel' {
        @{ Name='01-Einfuehrung'; Steuerung='-career-drive-check' }
        @{ Name='02-Auftakt'; Stand=(Anschluss '8296baf93e6e42bf89cafe01dd286abf'); Optionen='-night-legacy-drive 0' }
        @{ Name='02-Leyla'; Stand=(Anschluss '30a3f74405054e12a28d54dc122233b0'); Argument='-chapter2-continue'; Optionen='-drive-from-new-game -chapter2-leyla'; Pruefklasse='NeonStartBisGleis' }
        @{ Name='02-Martin'; Stand=(Anschluss '30a3f74405054e12a28d54dc122233b0'); Argument='-chapter2-continue'; Optionen='-drive-from-new-game'; Pruefklasse='NeonStartBisGleis' }
        @{ Name='03-Drei-Etappen'; Stand=(Join-Path $stufen 'Kapitel2-Freigabe/Kapitel2-Martin.json'); Argument='-chapter3-fixture' }
        @{ Name='03-Zusatzfahrt'; Stand=(Join-Path $stufen 'Kapitel2-Freigabe/Kapitel2-Martin.json'); Argument='-chapter3-fixture'; Optionen='-chapter3-road-assistance'; Pruefklasse='NeonKonvoiPruefung' }
        @{ Name='04-B-Kassette'; Stand=(Anschluss '68294a8a241e4727b28ffd99ef54645e'); Argument='-east-gate-fixture' }
        @{ Name='04-C-Mira-oeffentlich'; Erzeugt='04-B-Kassette/Seite-B-Zwischenstand.json'; Argument='-side-c-fixture' }
        @{ Name='04-C-Niko-privat'; Erzeugt='04-B-Kassette/Seite-B-Zwischenstand.json'; Argument='-side-c-fixture'; Optionen='-east-gate-keep-private' }
        @{ Name='05-Archiv'; Stand=(Anschluss 'be1f1e61f95d4a2da9bd931e76fbca8a'); Optionen='-night-actions 4' }
        @{ Name='05-Archiv-Ausfahrt'; Stand=(Anschluss 'be1f1e61f95d4a2da9bd931e76fbca8a'); Optionen='-night-actions 4 -chapter3-road-assistance -night-clear-departure'; Pruefklasse='NeonKonvoiPruefung' }
        @{ Name='05-Fox'; Stand=(Anschluss '74dadda651fa4cfba876a4b46ae96fd8'); Optionen='-night-actions 3' }
        @{ Name='05-Fox-Ankunft'; Stand=(Anschluss '5710f9ff029a4f7cb028c6f1f279e61e'); Optionen='-night-actions 1 -chapter3-road-assistance -night-reach-fontanelles-bay'; Pruefklasse='NeonKonvoiPruefung' }
        @{ Name='05-Einladung-persoenlich'; Stand=(Anschluss '5e790f502b9748ff932b1dc01519fae3'); Optionen='-night-actions 1' }
        @{ Name='05-Einladung-offen'; Stand=(Anschluss '5e790f502b9748ff932b1dc01519fae3'); Optionen='-night-actions 1 -night-open-invites' }
        @{ Name='05-Einladung-Gleis'; Stand=(Anschluss '29c0a841af8f4c3fba91a1df9622e351'); Optionen='-night-actions 1' }
        @{ Name='06-Richtzeit-erreicht'; Stand=(Anschluss '71d027e25a2b4449bc07719f98ba8250'); Optionen='-night-actions 2 -night-fast-lap' }
        @{ Name='06-Richtzeit-verpasst'; Stand=(Anschluss '71d027e25a2b4449bc07719f98ba8250'); Optionen='-night-actions 2' }
        @{ Name='06-Jona'; Stand=(Anschluss '63296030e0814bb593831406e3c8ebb6'); Optionen='-night-actions 4' }
        @{ Name='06-Jona-Ausfahrt'; Stand=(Anschluss '63296030e0814bb593831406e3c8ebb6'); Optionen='-night-actions 4 -chapter3-road-assistance -night-clear-departure'; Pruefklasse='NeonKonvoiPruefung' }
        @{ Name='07-Routenplan'; Stand=(Anschluss '1fc89d0c661440c5ac0970d29a10cc63'); Optionen='-night-route-audit' }
        @{ Name='07-Probefahrt-Panorama'; Stand=(Anschluss '714f8a404f2e4d91b5c021118a03cbb7'); Optionen='-night-actions 3' }
    }
    'Treffen' {
        @{ Name='08-Treffen'; Stand=(Anschluss '61c7cace600f499985f69bc60ed8880c'); Optionen='-night-actions 2' }
    }
}

if ($Nur) {
    $unbekannt = $Nur | Where-Object { $_ -notin $faelle.Name }
    if ($unbekannt) { throw "Unbekannter Prüffall ($($unbekannt -join ', '))" }
    $faelle = @($faelle | Where-Object { $_.Name -in $Nur })
}
if ($Anschlussstand -and (@($faelle).Count -ne 1 -or !$faelle[0].Stand)) {
    throw 'Ein eigener Anschlussstand setzt einen einzelnen Prüffall mit Spielstand voraus.'
}
foreach ($fall in $faelle) {
    $out = Join-Path $root $fall.Name
    if (Test-Path -LiteralPath $out) { throw "Prüfordner ist belegt ($out)" }
    [IO.Directory]::CreateDirectory($out) | Out-Null
    try {
        $argsText = if ($fall.Steuerung) { $fall.Steuerung } else { '-career-chapter3-check' }
        $argsText += ' "' + $out + '" -force-d3d11 -screen-fullscreen 0 -screen-width ' + $breite + ' -screen-height ' + $hoehe
        $argsText += ' -logFile "' + (Join-Path $out 'Player.log') + '"'
        $fixture = if ($Anschlussstand) { (Resolve-Path -LiteralPath $Anschlussstand).Path }
            elseif ($fall.Erzeugt) { Join-Path $root $fall.Erzeugt } else { $fall.Stand }
        $proof = [ordered]@{ exe=$exe; buildGuid=$quittung.buildGuid; sourceRevision=$quittung.sourceRevision }
        if ($fixture) {
            $hash = (Get-FileHash -LiteralPath $fixture).Hash
            $argument = if ($fall.Argument) { $fall.Argument } else { '-night-story-fixture' }
            $argsText += ' ' + $argument + ' "' + $fixture + '"'
            $proof.spielstand = $fixture
            $proof.spielstandSha256 = $hash
        }
        $argsText += ' ' + $fall.Optionen
        $proof.optionen = $argsText
        $proof | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'Herkunft.json') -Encoding utf8
        $player = $exe
        if ($fall.Pruefklasse) {
            $tool = Join-Path $projekt 'Tools/Kapitel3-Fahrtest/Pruefansicht.py'
            $sources = if ($fall.Pruefklasse -eq 'NeonKonvoiPruefung') {
                $fahrt = Split-Path -Parent $tool
                'NeonKonvoiPruefung.cs.txt','PrueffahrerHof.cs.txt','PrueffahrerVerkehr.cs.txt' |
                    ForEach-Object { Join-Path $fahrt $_ }
            } else { Join-Path $PSScriptRoot ($fall.Pruefklasse + '.cs.txt') }
            $ansicht = Join-Path $out 'Pruefansicht'
            py -3.12 $tool --build $exe --output $ansicht --main $fall.Pruefklasse --source $sources
            if ($LASTEXITCODE) { throw 'Prüfansicht konnte nicht erzeugt werden.' }
            $player = (Get-Content -Raw -LiteralPath (Join-Path $ansicht 'Herkunft.json') | ConvertFrom-Json).testExe
        }
        $game = & $start -Exe $player -Argumente $argsText
        if (!$game.WaitForExit(2700000)) {
            $game.CloseMainWindow() | Out-Null
            throw '45 Minuten Laufzeit erreicht.'
        }
        if ($game.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $out 'Ergebnis.txt'))) {
            throw "Player-Assistent meldet Exitcode $($game.ExitCode)."
        }
        "$($fall.Name) PASS"
    } catch {
        "$($fall.Name) FEHLER $($_.Exception.Message)" |
            Tee-Object -FilePath (Join-Path $out 'Pruefablauf.txt')
    }
}
