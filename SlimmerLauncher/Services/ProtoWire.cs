using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ZstdSharp;

namespace SlimmerLauncher.Services;

public static class ProtoWire
{
    public static byte[] DecompressZstd(byte[] compressed)
    {
        using var decompressor = new Decompressor();
        return decompressor.Unwrap(compressed).ToArray();
    }

    public static ulong ReadVarint(ReadOnlySpan<byte> buf, ref int pos)
    {
        ulong result = 0;
        int shift = 0;
        while (pos < buf.Length)
        {
            byte b = buf[pos++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return result;
            shift += 7;
        }
        return result;
    }

    public static IEnumerable<(int FieldNumber, ulong VarintValue, ReadOnlyMemory<byte> BytesValue, int WireType)> IterateFields(ReadOnlyMemory<byte> data)
    {
        var results = new List<(int, ulong, ReadOnlyMemory<byte>, int)>();
        var span = data.Span;
        int pos = 0;
        while (pos < span.Length)
        {
            ulong tag = ReadVarint(span, ref pos);
            int fieldNum = (int)(tag >> 3);
            int wireType = (int)(tag & 7);
            if (wireType == 0)
            {
                ulong val = ReadVarint(span, ref pos);
                results.Add((fieldNum, val, ReadOnlyMemory<byte>.Empty, wireType));
            }
            else if (wireType == 2)
            {
                int len = (int)ReadVarint(span, ref pos);
                if (len < 0 || pos + len > span.Length) break;
                results.Add((fieldNum, 0, data.Slice(pos, len), wireType));
                pos += len;
            }
            else if (wireType == 5)
            {
                pos += 4;
            }
            else if (wireType == 1)
            {
                pos += 8;
            }
            else
            {
                break;
            }
        }
        return results;
    }

    public static Dictionary<int, (ulong Varint, byte[] Bytes)> ParseFlatMap(ReadOnlySpan<byte> data)
    {
        var dict = new Dictionary<int, (ulong, byte[])>();
        int pos = 0;
        while (pos < data.Length)
        {
            ulong tag = ReadVarint(data, ref pos);
            int fieldNum = (int)(tag >> 3);
            int wireType = (int)(tag & 7);
            if (wireType == 0)
            {
                dict[fieldNum] = (ReadVarint(data, ref pos), []);
            }
            else if (wireType == 2)
            {
                int len = (int)ReadVarint(data, ref pos);
                if (len < 0 || pos + len > data.Length) break;
                dict[fieldNum] = (0, data.Slice(pos, len).ToArray());
                pos += len;
            }
            else if (wireType == 5) pos += 4;
            else if (wireType == 1) pos += 8;
            else break;
        }
        return dict;
    }

    public sealed record ParsedPatchAsset(
        string Name,
        long Size,
        string Md5,
        Dictionary<string, ParsedPatchChunk> ByVersionTag);

    public sealed record ParsedPatchChunk(
        string PatchName,
        string VersionTag,
        string BuildId,
        long PatchSize,
        string PatchMd5,
        long PatchOffset,
        long PatchLength,
        string OriginalFileName,
        long OriginalFileLength,
        string OriginalFileMd5);

    public sealed record ParsedManifestAsset(
        string Name,
        long Size,
        string Md5,
        int Type,
        List<(string ChunkName, string ChunkMd5, long Offset, long CompSize, long DecompSize)> Chunks);

    public static (List<ParsedPatchAsset> Assets, Dictionary<string, List<(string Name, long Size, string Md5)>> Unused) ParseSophonPatchProto(byte[] rawProto)
    {
        var assets = new List<ParsedPatchAsset>();
        var unused = new Dictionary<string, List<(string, long, string)>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (fnum, _, bytesVal, wtype) in IterateFields(rawProto))
        {
            if (wtype != 2) continue;
            if (fnum == 1)
            {
                string name = "", md5 = "";
                long size = 0;
                var byTag = new Dictionary<string, ParsedPatchChunk>(StringComparer.OrdinalIgnoreCase);

                foreach (var (af, av, ab, aw) in IterateFields(bytesVal))
                {
                    if (af == 1 && aw == 2) name = Encoding.UTF8.GetString(ab.Span);
                    else if (af == 2 && aw == 0) size = (long)av;
                    else if (af == 3 && aw == 2) md5 = Encoding.UTF8.GetString(ab.Span);
                    else if (af == 4 && aw == 2)
                    {
                        string vtag = "";
                        string pName = "", pVTag = "", pBuild = "", pMd5 = "", origName = "", origMd5 = "";
                        long pSize = 0, pOff = 0, pLen = 0, origLen = 0;

                        foreach (var (infF, _, infB, infW) in IterateFields(ab))
                        {
                            if (infF == 1 && infW == 2) vtag = Encoding.UTF8.GetString(infB.Span);
                            else if (infF == 2 && infW == 2)
                            {
                                foreach (var (cf, cv, cb, cw) in IterateFields(infB))
                                {
                                    if (cf == 1 && cw == 2) pName = Encoding.UTF8.GetString(cb.Span);
                                    else if (cf == 2 && cw == 2) pVTag = Encoding.UTF8.GetString(cb.Span);
                                    else if (cf == 3 && cw == 2) pBuild = Encoding.UTF8.GetString(cb.Span);
                                    else if (cf == 4 && cw == 0) pSize = (long)cv;
                                    else if (cf == 5 && cw == 2) pMd5 = Encoding.UTF8.GetString(cb.Span);
                                    else if (cf == 6 && cw == 0) pOff = (long)cv;
                                    else if (cf == 7 && cw == 0) pLen = (long)cv;
                                    else if (cf == 8 && cw == 2) origName = Encoding.UTF8.GetString(cb.Span);
                                    else if (cf == 9 && cw == 0) origLen = (long)cv;
                                    else if (cf == 10 && cw == 2) origMd5 = Encoding.UTF8.GetString(cb.Span);
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(vtag))
                        {
                            byTag[vtag] = new ParsedPatchChunk(pName, pVTag, pBuild, pSize, pMd5, pOff, pLen, origName, origLen, origMd5);
                        }
                    }
                }
                assets.Add(new ParsedPatchAsset(name, size, md5, byTag));
            }
            else if (fnum == 2)
            {
                string vtag = "";
                var list = new List<(string, long, string)>();
                foreach (var (uf, _, ub, uw) in IterateFields(bytesVal))
                {
                    if (uf == 1 && uw == 2) vtag = Encoding.UTF8.GetString(ub.Span);
                    else if (uf == 2 && uw == 2)
                    {
                        foreach (var (uif, _, uib, uiw) in IterateFields(ub))
                        {
                            if (uif == 1 && uiw == 2)
                            {
                                string fn = "", fmd5 = "";
                                long fsize = 0;
                                foreach (var (uff, ufv, ufb, ufw) in IterateFields(uib))
                                {
                                    if (uff == 1 && ufw == 2) fn = Encoding.UTF8.GetString(ufb.Span);
                                    else if (uff == 2 && ufw == 0) fsize = (long)ufv;
                                    else if (uff == 3 && ufw == 2) fmd5 = Encoding.UTF8.GetString(ufb.Span);
                                }
                                if (!string.IsNullOrEmpty(fn)) list.Add((fn, fsize, fmd5));
                            }
                        }
                    }
                }
                if (!string.IsNullOrEmpty(vtag)) unused[vtag] = list;
            }
        }

        return (assets, unused);
    }

    public static List<ParsedManifestAsset> ParseSophonManifestProto(byte[] rawProto)
    {
        var assets = new List<ParsedManifestAsset>();
        foreach (var (fnum, _, bytesVal, wtype) in IterateFields(rawProto))
        {
            if (fnum != 1 || wtype != 2) continue;
            string name = "", md5 = "";
            long size = 0;
            int type = 0;
            var chunks = new List<(string, string, long, long, long)>();

            foreach (var (af, av, ab, aw) in IterateFields(bytesVal))
            {
                if (af == 1 && aw == 2) name = Encoding.UTF8.GetString(ab.Span);
                else if (af == 2 && aw == 2)
                {
                    string cname = "", cmd5 = "";
                    long off = 0, comp = 0, decomp = 0;
                    foreach (var (cf, cv, cb, cw) in IterateFields(ab))
                    {
                        if (cf == 1 && cw == 2) cname = Encoding.UTF8.GetString(cb.Span);
                        else if (cf == 2 && cw == 2) cmd5 = Encoding.UTF8.GetString(cb.Span);
                        else if (cf == 3 && cw == 0) off = (long)cv;
                        else if (cf == 4 && cw == 0) comp = (long)cv;
                        else if (cf == 5 && cw == 0) decomp = (long)cv;
                    }
                    chunks.Add((cname, cmd5, off, comp, decomp));
                }
                else if (af == 3 && aw == 0) type = (int)av;
                else if (af == 4 && aw == 0) size = (long)av;
                else if (af == 5 && aw == 2) md5 = Encoding.UTF8.GetString(ab.Span);
            }

            if (!string.IsNullOrEmpty(name))
                assets.Add(new ParsedManifestAsset(name, size, md5, type, chunks));
        }
        return assets;
    }
}