using System.IO;
using System.Text;
using ANNW;
using XingyiStarry.Mp.Protocol;

namespace XingyiStarry.Mp.Game;

internal static class MapPreviewSerializer
{
    internal static byte[] Capture(DynOb source)
    {
        var preview = new DynOb();
        preview.SetKey("terrain", source.GetKey_Obj("terrain"));
        preview.SetKey("commander", source.GetKey_Obj("commander"));
        if (source.HasKey("units")) preview.SetKey("units", source.GetKey_Obj("units"));
        // The native save preview filters unit dots through the saved visibility map.
        if (source.HasKey("fow")) preview.SetKey("fow", source.GetKey_Obj("fow"));
        if (source.HasKey("lock_fow_setting")) preview.SetKey("lock_fow_setting", source.GetKey_Enum("lock_fow_setting", FOW_Type.None));
        if (source.HasKey("lock_win_condition")) preview.SetKey("lock_win_condition", source.GetKey_Enum("lock_win_condition", SkirmishWinCondition.None));
        if (source.HasKey("lock_quick_start")) preview.SetKey("lock_quick_start", source.GetKey_Enum("lock_quick_start", QuickStartSetting.None));
        if (source.HasKey("expose_diff_flags")) preview.SetKey("expose_diff_flags", source.GetKey_Int("expose_diff_flags"));
        var plain = Encoding.UTF8.GetBytes(preview.ToString());
        if (plain.Length > ProtocolConstants.MaxExpandedMapPreviewBytes) throw new InvalidDataException("Map preview data is too large.");
        var compressed = SnapshotCodec.Compress(plain);
        if (compressed.Length > ProtocolConstants.MaxMapPreviewBytes) throw new InvalidDataException("Compressed map preview data is too large.");
        return compressed;
    }
}
