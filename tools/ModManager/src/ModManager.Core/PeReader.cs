using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace ModManager.Core;

/// <summary>Reads managed DLL metadata without loading or running the assembly.</summary>
public static class PeReader
{
    /// <summary>Returns the bytes of an embedded manifest resource, or null if the DLL has none by that name.</summary>
    public static byte[]? ReadManifestResource(string dllPath, string resourceName)
    {
        using FileStream fs = File.OpenRead(dllPath);
        return ReadManifestResource(fs, resourceName);
    }

    public static byte[]? ReadManifestResource(Stream dll, string resourceName)
    {
        using PEReader pe = new(dll, PEStreamOptions.LeaveOpen);
        if (!pe.HasMetadata)
        {
            return null;
        }
        MetadataReader md = pe.GetMetadataReader();
        foreach (ManifestResourceHandle h in md.ManifestResources)
        {
            ManifestResource res = md.GetManifestResource(h);
            if (!res.Implementation.IsNil || md.GetString(res.Name) != resourceName)
            {
                continue;
            }
            CorHeader? cor = pe.PEHeaders.CorHeader;
            if (cor is null)
            {
                return null;
            }
            PEMemoryBlock block = pe.GetSectionData(cor.ResourcesDirectory.RelativeVirtualAddress);
            BlobReader br = block.GetReader((int)res.Offset, block.Length - (int)res.Offset);
            int length = br.ReadInt32();
            return br.ReadBytes(length);
        }
        return null;
    }

    public static string? ReadManifestResourceText(string dllPath, string resourceName)
    {
        byte[]? bytes = ReadManifestResource(dllPath, resourceName);
        return bytes is null ? null : new UTF8Encoding(false).GetString(bytes).TrimStart('﻿');
    }

    /// <summary>AssemblyInformationalVersion ("Product version"), e.g. "0.2.0" or "0.2.0+dev.3f9c2a1".</summary>
    public static string? ReadInformationalVersion(string dllPath)
    {
        using FileStream fs = File.OpenRead(dllPath);
        return ReadInformationalVersion(fs);
    }

    public static string? ReadInformationalVersion(Stream dll)
    {
        using PEReader pe = new(dll, PEStreamOptions.LeaveOpen);
        if (!pe.HasMetadata)
        {
            return null;
        }
        MetadataReader md = pe.GetMetadataReader();
        foreach (CustomAttributeHandle h in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            CustomAttribute attr = md.GetCustomAttribute(h);
            if (attr.Constructor.Kind != HandleKind.MemberReference)
            {
                continue;
            }
            MemberReference ctor = md.GetMemberReference((MemberReferenceHandle)attr.Constructor);
            if (ctor.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }
            TypeReference type = md.GetTypeReference((TypeReferenceHandle)ctor.Parent);
            if (md.GetString(type.Name) != "AssemblyInformationalVersionAttribute")
            {
                continue;
            }
            // Custom attribute blob: prolog 0x0001, then a SerString (compressed length + UTF-8).
            BlobReader br = md.GetBlobReader(attr.Value);
            if (br.ReadUInt16() != 1)
            {
                return null;
            }
            return br.ReadSerializedString();
        }
        return null;
    }
}
