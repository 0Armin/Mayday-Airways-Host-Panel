# Build an optional, local-only assembly for this exact version. Never overwrite the game's file.
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot '..\MaydayAirways_Data\Managed\Assembly-CSharp.dll'
if((Get-FileHash $source).Hash -ne 'D4D78955C22C54AB4A48415966D4460399F25B70A6FC5D43882D08598ACD11D2'){throw 'Game version changed. Recheck the host protection hooks before rebuilding.'}
$sdkRoot=Join-Path (Split-Path (Get-Command dotnet).Source) "sdk"
$cecil=Get-ChildItem $sdkRoot -Recurse -Filter Mono.Cecil.dll | Where-Object FullName -Match 'net6.0' | Select-Object -First 1
Add-Type -Path $cecil.FullName
$r=[Mono.Cecil.DefaultAssemblyResolver]::new()
$r.AddSearchDirectory((Split-Path (Resolve-Path $source)))
$rp=[Mono.Cecil.ReaderParameters]::new()
$rp.AssemblyResolver=$r
$a=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $source).Path,$rp)
$mod=$a.MainModule
$player=$mod.GetType('Mayday.PlayerNet')
$motor=$mod.GetType('Mayday.Players.PlayerMotor')
$tumble=$mod.GetType('Mayday.Players.PlayerTumble')
function Add-HostShieldField($owner) {
    $field=[Mono.Cecil.FieldDefinition]::new('HostPanelProtected',[Mono.Cecil.FieldAttributes]'Static,Public',$owner)
    $owner.Fields.Add($field)
    return $field
}
function Add-HostShieldGuard($type,$name,$field,$arg) {
    $methods=@($type.Methods | Where-Object Name -eq $name)
    if($methods.Count -ne 1){throw "Unexpected method count for $name"}
    $m=$methods[0]
    $il=$m.Body.GetILProcessor()
    $start=$m.Body.Instructions[0]
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldsfld,$field))
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Brfalse,$start))
    $il.InsertBefore($start,$il.Create($arg))
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldsfld,$field))
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Bne_Un,$start))
    if($m.ReturnType.Name -eq 'Boolean'){$il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0))}
    elseif($m.ReturnType.Name -ne 'Void'){throw "Unexpected result for $name"}
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ret))
}
$p=Add-HostShieldField $player
$m=Add-HostShieldField $motor
foreach($name in 'ServerKill','ServerKnockback','ServerStunSynced'){Add-HostShieldGuard $player $name $p ([Mono.Cecil.Cil.OpCodes]::Ldarg_0)}
foreach($name in 'ServerHit','ServerTumble'){Add-HostShieldGuard $tumble $name $p ([Mono.Cecil.Cil.OpCodes]::Ldarg_1)}
Add-HostShieldGuard $motor 'BeginDying' $m ([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
$dest=Join-Path $PSScriptRoot 'shield'
New-Item -ItemType Directory -Force $dest | Out-Null
$tmp=Join-Path $dest 'Assembly-CSharp.tmp'
$a.Write($tmp)
Move-Item -LiteralPath $tmp -Destination (Join-Path $dest 'Assembly-CSharp.dll') -Force
$a.Dispose()
$r.Dispose()
