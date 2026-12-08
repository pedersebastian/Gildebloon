# Fails when the released mod uses anything of Custom Boss Challenge outside its boss API (CustomBossChallenge.Api): the rest
# can change in any CBC release. Give it a Release build's Gildebloon.dll; only its metadata is read, nothing is run.
# CustomBossChallenge.Config.BossOptions is allowed too: the API's hooks hand it out.
# A const of CBC's is copied into the mod and leaves no reference here, so those are for the reader of the code.
param([Parameter(Mandatory)] [string] $Dll)

$ErrorActionPreference = "Stop"
$handedOut = @("CustomBossChallenge.Config.BossOptions")
$stream = [IO.File]::OpenRead((Resolve-Path $Dll))
try {
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)

    $outside = foreach ($handle in $md.TypeReferences) {
        $type = $md.GetTypeReference($handle)
        if ($type.ResolutionScope.Kind -ne "AssemblyReference") { continue }
        $assembly = $md.GetAssemblyReference([System.Reflection.Metadata.AssemblyReferenceHandle] $type.ResolutionScope)
        if ($md.GetString($assembly.Name) -ne "CustomBossChallenge") { continue }
        $namespace = $md.GetString($type.Namespace)
        if ($namespace -ne "CustomBossChallenge.Api" -and -not $namespace.StartsWith("CustomBossChallenge.Api.")) {
            $name = "$namespace.$($md.GetString($type.Name))"
            if ($name -notin $handedOut) { $name }
        }
    }
}
finally {
    $stream.Dispose()
}

if ($outside) {
    Write-Host "Outside CBC's boss API:"
    $outside | Sort-Object | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "Only CBC's boss API is used."
