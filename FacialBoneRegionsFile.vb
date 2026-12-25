Imports System.Text.Json
Imports System.Numerics

' ============================================================================
' Parser for the per-race face bone region JSON files shipped by vanilla FO4.
'
'   Meshes\Actors\Character\CharacterAssets\HumanRaceFacialBoneRegions<Gender>.txt
'   Meshes\Actors\Character\CharacterAssets\GhoulRaceFacialBoneRegions<Gender>.txt
'   Meshes\Actors\Character\CharacterAssets\PowerArmorRaceFacialBoneRegions<Gender>.txt
'
' Format (JSON array of region objects):
'   [
'     {
'       "AssociatedTintGroup": "Brows",
'       "BonesA": [
'         {
'           "Bone": "bone_C_MasterEyebrow",      // NOTE: without "skin_" prefix!
'           "Maxima": { Position{x,y,z}, Rotation{x,y,z}, Scale{x,y,z} },
'           "Minima": { ... }
'         },
'         ...
'       ],
'       "Defaults": { Position, Rotation, Scale },
'       "ID": 100000,                              // ← NPC FMRI value
'       "Name": "Eyebrows - Full"                  // ← English display name (FMRN)
'     },
'     ...
'   ]
'
' The ID field matches the uint32 FMRI read from NPC FMRI/FMRS subrecords.
' Applying FMRS means: look up by ID, iterate over BonesA, compute each bone's
' delta transform by lerping Minima-Defaults-Maxima with the FMRS floats
' (9 total in the record: PosXYZ, RotXYZ, Scale, + 2 trailing zeros we ignore).
' ============================================================================

''' <summary>A single bone entry inside a FacialBoneRegion, with its min/max transforms.</summary>
Public Class FacialBoneEntry
    Public Property Bone As String = ""            ' Raw name from JSON (prefix "bone_", not "skin_bone_")
    Public Property MinimaPosition As Vector3
    Public Property MinimaRotation As Vector3      ' Euler degrees
    Public Property MinimaScale As Vector3         ' Additive offset (0 = no change, not 1.0)
    Public Property MaximaPosition As Vector3
    Public Property MaximaRotation As Vector3
    Public Property MaximaScale As Vector3
End Class

''' <summary>A single region from the FacialBoneRegions JSON file.</summary>
Public Class FacialBoneRegion
    Public Property ID As UInteger                 ' Matches NPC FMRI
    Public Property Name As String = ""            ' English display name (FMRN)
    Public Property AssociatedTintGroup As String = ""
    ''' <summary>Name of the MorphGroup this region semantically belongs to ("Eyes", "Forehead",
    ''' "Nose", "Mouth", etc.). Empty when the region is standalone. Used by the editor to group
    ''' regions in the Bone Regions tab the same way CK chargen presents them.</summary>
    Public Property AssociatedMorphGroup As String = ""
    ''' <summary>HDPT.PartType label this region is associated with ("Facial Hair", "Eyes", etc.).
    ''' Editor-side hint for filtering — the render does not consult it.</summary>
    Public Property AssociatedHeadPartType As String = ""
    Public Property DefaultPosition As Vector3
    Public Property DefaultRotation As Vector3
    Public Property DefaultScale As Vector3
    Public Property Bones As New List(Of FacialBoneEntry)
    ''' <summary>pre-S7 paso 11 (F1-H4 unidad 5, B'1 «como el juego», decision del usuario del 3-dic): the region carries the key
    ''' <c>"IsNeckRegion"</c>, whatever its value. The loader 0x14068E6D0 calls Json::Value::isMember (0x1411D3830) with "IsNeckRegion"
    ''' (0x14068EFBF..FC9) and never reads the value: "true" as text (the human male and both ghoul tables), true, or even false count the
    ''' same. The race's neck region of the sex is the LAST region of the file with the key (0x14068EFD6..FEA writes
    ''' [[race + 0x698 + sex*8] + 0x48] for each one): <see cref="FacialBoneRegionsFile.NeckRegionId"/>. Before: only a JSON boolean counted,
    ''' so only the human female table had a neck region (analisis_huesos §4.1, rev-h32).</summary>
    Public Property IsNeckRegion As Boolean
End Class

''' <summary>Parsed FacialBoneRegions JSON file. Maps FMRI index → region data.</summary>
Public Class FacialBoneRegionsFile
    Public Property Regions As New Dictionary(Of UInteger, FacialBoneRegion)

    ''' <summary>pre-S7 paso 11 (B'1): the ID of the file's neck region, the LAST region (in the file's order) that carries the key
    ''' "IsNeckRegion" (0x14068EFD6..FEA overwrites [[race + 0x698 + sex*8] + 0x48] for each one); Nothing when none carries it (the pointer
    ''' stays null). Read by FO4_Base_Library.BoneScaleArray.NnamDelActor on the table of the actor's sex.</summary>
    Public Property NeckRegionId As UInteger?

    ''' <summary>Load and parse a FacialBoneRegions JSON file from raw bytes. Returns Nothing on failure.</summary>
    Public Shared Function ParseFromBytes(data As Byte()) As FacialBoneRegionsFile
        If data Is Nothing OrElse data.Length = 0 Then Return Nothing

        Try
            Dim json = System.Text.Encoding.UTF8.GetString(data)
            Using doc As JsonDocument = JsonDocument.Parse(json, New JsonDocumentOptions With {.CommentHandling = JsonCommentHandling.Skip, .AllowTrailingCommas = True})
                If doc.RootElement.ValueKind <> JsonValueKind.Array Then Return Nothing

                Dim result As New FacialBoneRegionsFile
                For Each regionElem In doc.RootElement.EnumerateArray()
                    ' Parse each region in isolation: a single malformed region (bad ID, an out-of-range
                    ' number that throws in GetUInt32/GetSingle, etc.) must skip only that region, not
                    ' discard the whole file. ParseRegion returns Nothing for a missing/invalid ID, and
                    ' a throw is caught here and the region is skipped.
                    Try
                        Dim region = ParseRegion(regionElem)
                        If region IsNot Nothing Then
                            result.Regions(region.ID) = region
                            If region.IsNeckRegion Then result.NeckRegionId = region.ID
                        End If
                    Catch
                        ' Skip this region only; keep parsing the rest of the file.
                    End Try
                Next
                Return result
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Private Shared Function ParseRegion(elem As JsonElement) As FacialBoneRegion
        If elem.ValueKind <> JsonValueKind.Object Then Return Nothing

        Dim region As New FacialBoneRegion
        Dim prop As JsonElement

        If elem.TryGetProperty("ID", prop) AndAlso prop.ValueKind = JsonValueKind.Number Then
            region.ID = prop.GetUInt32()
        Else
            Return Nothing  ' ID is required
        End If

        If elem.TryGetProperty("Name", prop) AndAlso prop.ValueKind = JsonValueKind.String Then
            region.Name = prop.GetString()
        End If

        If elem.TryGetProperty("AssociatedTintGroup", prop) AndAlso prop.ValueKind = JsonValueKind.String Then
            region.AssociatedTintGroup = prop.GetString()
        End If

        If elem.TryGetProperty("AssociatedMorphGroup", prop) AndAlso prop.ValueKind = JsonValueKind.String Then
            region.AssociatedMorphGroup = prop.GetString()
        End If

        If elem.TryGetProperty("AssociatedHeadPartType", prop) AndAlso prop.ValueKind = JsonValueKind.String Then
            region.AssociatedHeadPartType = prop.GetString()
        End If

        ' pre-S7 paso 11 (B'1): the key's presence, not its value (Json::Value::isMember 0x1411D3830 at 0x14068EFBF..FC9).
        region.IsNeckRegion = elem.TryGetProperty("IsNeckRegion", prop)

        If elem.TryGetProperty("Defaults", prop) AndAlso prop.ValueKind = JsonValueKind.Object Then
            ParseTransform(prop, region.DefaultPosition, region.DefaultRotation, region.DefaultScale)
        End If

        If elem.TryGetProperty("BonesA", prop) AndAlso prop.ValueKind = JsonValueKind.Array Then
            For Each boneElem In prop.EnumerateArray()
                Dim bone = ParseBone(boneElem)
                If bone IsNot Nothing Then region.Bones.Add(bone)
            Next
        End If

        Return region
    End Function

    Private Shared Function ParseBone(elem As JsonElement) As FacialBoneEntry
        If elem.ValueKind <> JsonValueKind.Object Then Return Nothing

        Dim entry As New FacialBoneEntry
        Dim prop As JsonElement

        If elem.TryGetProperty("Bone", prop) AndAlso prop.ValueKind = JsonValueKind.String Then
            entry.Bone = prop.GetString()
        Else
            Return Nothing  ' Bone name required
        End If

        If elem.TryGetProperty("Maxima", prop) AndAlso prop.ValueKind = JsonValueKind.Object Then
            ParseTransform(prop, entry.MaximaPosition, entry.MaximaRotation, entry.MaximaScale)
        End If

        If elem.TryGetProperty("Minima", prop) AndAlso prop.ValueKind = JsonValueKind.Object Then
            ParseTransform(prop, entry.MinimaPosition, entry.MinimaRotation, entry.MinimaScale)
        End If

        Return entry
    End Function

    ''' <summary>Parse a {Position, Rotation, Scale} triple of NiPoint3 vectors from a JSON object.</summary>
    Private Shared Sub ParseTransform(elem As JsonElement,
                                      ByRef pos As Vector3,
                                      ByRef rot As Vector3,
                                      ByRef scale As Vector3)
        Dim sub_ As JsonElement
        If elem.TryGetProperty("Position", sub_) Then pos = ParseVec3(sub_)
        If elem.TryGetProperty("Rotation", sub_) Then rot = ParseVec3(sub_)
        If elem.TryGetProperty("Scale", sub_) Then scale = ParseVec3(sub_)
    End Sub

    Private Shared Function ParseVec3(elem As JsonElement) As Vector3
        If elem.ValueKind <> JsonValueKind.Object Then Return Vector3.Zero

        Dim x As Single = 0, y As Single = 0, z As Single = 0
        Dim prop As JsonElement
        If elem.TryGetProperty("x", prop) Then x = ComoFloatDelMotor(prop)
        If elem.TryGetProperty("y", prop) Then y = ComoFloatDelMotor(prop)
        If elem.TryGetProperty("z", prop) Then z = ComoFloatDelMotor(prop)
        Return New Vector3(x, y, z)
    End Function

    ''' <summary>pre-S7 FMRS (14-dic): a number of these files as Fallout 4 reads it. The loader (0x14068E6D0: "Minima" / "Position" / "x"
    ''' at 0x14068EA30..A72, the same for each vector) reads each component with JsonCpp's asFloat 0x1411CCAA0 by the value's type: null 0,0
    ''' (0x1411CCC01); an integer token (no '.', 'e' or 'E': JsonCpp's decodeNumber) cvtsi2ss of its int64 (0x1411CCBF1) or, beyond int64, of
    ''' its uint64 bits plus 2^64 when the top bit is set (0x1411CCBD1..BE1); a real token the DOUBLE rounded to float (cvtpd2ps, 0x1411CCBC1:
    ''' double rounding, not the direct rounding of GetSingle - 20 of the 7.316 numbers of the installed tables differ, the halfway ones like
    ''' 1.30000001192092896); a boolean 1,0 or 0,0 (0x1411CCBAC..BB1). A string, array or object throws in the exe; here it stays 0,0, as
    ''' before.</summary>
    Private Shared Function ComoFloatDelMotor(v As JsonElement) As Single
        Select Case v.ValueKind
            Case JsonValueKind.True : Return 1.0F
            Case JsonValueKind.False, JsonValueKind.Null : Return 0.0F
            Case JsonValueKind.Number
                Dim texto = v.GetRawText()
                If texto.IndexOfAny({"."c, "e"c, "E"c}) < 0 Then
                    Dim i As Long
                    If v.TryGetInt64(i) Then Return CSng(i)
                    Dim u As ULong
                    If v.TryGetUInt64(u) Then
                        Dim conSigno = BitConverter.ToInt64(BitConverter.GetBytes(u), 0)
                        Dim f = CSng(conSigno)
                        If conSigno < 0 Then f = f + BitConverter.UInt32BitsToSingle(&H5F800000UI)   ' 2^64, [0x14292973C]
                        Return f
                    End If
                End If
                Return CSng(v.GetDouble())
            Case Else
                Return 0.0F
        End Select
    End Function
End Class

