param([string]$pack)

foreach ($asset in @(
    @{ Source = 'gfx_compressible\common\gfx_capcom_nintendo.png'; Destination = 'intro\gfx_capcom_nintendo.png' },
    @{ Source = 'gfx_compressible\common\map_capcom_nintendo.bin'; Destination = 'intro\map_capcom_nintendo.bin' },
    @{ Source = 'gfx_compressible\common\flg_capcom_nintendo.bin'; Destination = 'intro\flags_capcom_nintendo.bin' },
    @{ Source = 'gfx_compressible\common\map_link_on_horse_closeup.bin'; Destination = 'intro\map_link_on_horse_closeup.bin' },
    @{ Source = 'gfx_compressible\common\flg_link_on_horse_closeup.bin'; Destination = 'intro\flags_link_on_horse_closeup.bin' },
    @{ Source = 'gfx_compressible\common\spr_link_on_horse_closeup.png'; Destination = 'intro\spr_link_on_horse_closeup.png' },
    @{ Source = 'gfx_compressible\common\gfx_link_on_horse_closeup_1.png'; Destination = 'intro\gfx_link_on_horse_closeup_1.png' },
    @{ Source = 'gfx_compressible\common\gfx_link_on_horse_closeup_2.png'; Destination = 'intro\gfx_link_on_horse_closeup_2.png' },
    @{ Source = 'gfx_compressible\common\gfx_link_on_horse_closeup_3.png'; Destination = 'intro\gfx_link_on_horse_closeup_3.png' },
    @{ Source = 'gfx_compressible\common\gfx_link_on_horse_closeup_4.png'; Destination = 'intro\gfx_link_on_horse_closeup_4.png' },
    @{ Source = 'gfx_compressible\common\spr_intro_outside_castle_sprites.png'; Destination = 'intro\spr_outside_castle.png' },
    @{ Source = 'gfx_compressible\common\gfx_intro_outside_castle_1.png'; Destination = 'intro\gfx_outside_castle_1.png' },
    @{ Source = 'gfx_compressible\common\gfx_intro_outside_castle_2.png'; Destination = 'intro\gfx_outside_castle_2.png' },
    @{ Source = 'gfx_compressible\common\gfx_intro_outside_castle_3.png'; Destination = 'intro\gfx_outside_castle_3.png' },
    @{ Source = 'gfx_compressible\common\map_intro_outside_castle.bin'; Destination = 'intro\map_outside_castle.bin' },
    @{ Source = 'gfx_compressible\common\flg_intro_outside_castle.bin'; Destination = 'intro\flags_outside_castle.bin' },
    @{ Source = 'gfx_compressible\common\gfx_titlescreen_tree_1.png'; Destination = 'intro\gfx_titlescreen_tree_1.png' },
    @{ Source = 'gfx_compressible\common\gfx_titlescreen_tree_2.png'; Destination = 'intro\gfx_titlescreen_tree_2.png' },
    @{ Source = 'gfx_compressible\common\gfx_titlescreen_7.png'; Destination = 'intro\gfx_titlescreen_7.png' },
    @{ Source = 'gfx_compressible\common\map_titlescreen_scroll_1.bin'; Destination = 'intro\map_titlescreen_scroll_1.bin' },
    @{ Source = 'gfx_compressible\common\flg_titlescreen_scroll_1.bin'; Destination = 'intro\flags_titlescreen_scroll_1.bin' },
    @{ Source = 'gfx_compressible\common\map_titlescreen_scroll_2.bin'; Destination = 'intro\map_titlescreen_scroll_2.bin' },
    @{ Source = 'gfx_compressible\common\flg_titlescreen_scroll_2.bin'; Destination = 'intro\flags_titlescreen_scroll_2.bin' },
    @{ Source = 'gfx_compressible\common\spr_obj_intro_tree.png'; Destination = 'intro\spr_tree_and_birds.png' },
    @{ Source = 'gfx_compressible\common\spr_obj_intro_clouds.png'; Destination = 'intro\spr_clouds.png' })) {
    Copy-GeneratedFile $asset.Source $asset.Destination $pack
}
