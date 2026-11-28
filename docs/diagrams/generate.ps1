# Regenerates ERD and class diagram. Run from anywhere:  powershell -File docs\diagrams\generate.ps1
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
sqllocaldb start MSSQLLocalDB | Out-Null
sqlcmd -S "(localdb)\MSSQLLocalDB" -d DiclinDb -W -h -1 -s "|" -i "$here\schema.sql" -o "$here\schema.txt"
if ($LASTEXITCODE -ne 0) { Write-Error "Could not read the DiclinDb schema."; exit 1 }
python "$here\generate_diagrams.py"
Remove-Item "$here\schema.txt" -ErrorAction SilentlyContinue