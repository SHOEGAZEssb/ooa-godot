# bipinBlossomFamilySpawner.s selects by house and stage, then personality
# from stage 4 on. Follow the actual pointers: lists share tails and a pointer
# can address another list's $00 terminator (right house, stage 0).
function Read-FamilyPointer([int]$address) {
    $pointer = [BitConverter]::ToUInt16($pack.Bytes, $address)
    if ($pointer -lt 0x4000 -or $pointer -ge 0x8000) {
        throw "$($pack.Game) $label invalid family pointer at $address."
    }
    return $bankBase + ($pointer -band 0x3fff)
}

$familyPlacements = @{}
foreach ($pack in @(
    @{ Game = 'ages'; Bytes = $romBytes; Symbols = $agesSymbols },
    @{ Game = 'seasons'; Bytes = $seasonsRomBytes; Symbols = $seasonsSymbols }
)) {
    $actors = [Collections.Generic.List[object]]::new()
    $familyPlacements[$pack.Game] = $actors
    $bankBase = $pack.Symbols['interactionCodeac'] -band (-bnot 0x3fff)
    foreach ($side in 0,1) {
        $house = @('left','right')[$side]
        $label = 'bank:{0:x2}:spawnBipinBlossomFamilyObjects@{1}HouseInteractions' -f ([int]($bankBase / 0x4000)), $house
        if (!$pack.Symbols.ContainsKey($label)) { throw "$($pack.Game) missing $label." }
        $table = $pack.Symbols[$label]
        foreach ($stage in 0..9) {
            $list = Read-FamilyPointer ($table + 2 * $stage)
            $variants = if ($stage -lt 4) { 1 } elseif ($stage -lt 7) { 3 } else { 4 }
            foreach ($variant in 0..($variants-1)) {
                $start = if ($variants -eq 1) { $list } else { Read-FamilyPointer ($list + 2 * $variant) }
                for ($at = $start; $pack.Bytes[$at] -ne 0; $at += 5) {
                    $id = [int]$pack.Bytes[$at]
                    $subid = [int]$pack.Bytes[$at+1]
                    if ($at - $start -ge 15 -or $id -notin 0x28,0x2b,0x35) {
                        throw "$($pack.Game) $label invalid stage $stage variant $variant actor at $at."
                    }
                    $animation = switch ($id) {
                        0x28 { if ($subid -eq 0) { 4 } elseif ($subid -eq 5) { 2 } else { 3 } }
                        0x2b { if ($subid -in 0,1,3) { 0 } else { 4 } }
                        0x35 {
                            $base = @(0,2,5,8,11,17,21,23)[$subid]
                            if ($subid -eq 5) { $base + 3 } else { $base }
                        }
                    }
                    $actors.Add(@{
                        Side = $side; Stage = $stage; Personality = if ($variants -eq 1) { -1 } else { $variant }
                        Id = $id; Subid = $subid; Var03 = $pack.Bytes[$at+2]
                        Y = $pack.Bytes[$at+3]; X = $pack.Bytes[$at+4]; InitialAnimation = $animation
                    })
                }
            }
        }
    }
    if ($actors.Count -ne 72) { throw "$($pack.Game) expected 72 family placements, found $($actors.Count)." }
}
