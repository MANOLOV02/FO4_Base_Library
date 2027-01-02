Option Strict On
Option Explicit On

Imports System.IO

''' <summary>THE BYTES OF A FILE OF DATA THAT IS OPENED BY ITS PATH. Who asks for it opens it in the game through the resource system (BSResourceNiBinaryStream: LooksMenu, SkinInterface.cpp:492
''' and CharGenInterface.cpp:688 / :756 / :1223; HHS, 0x18001E690), which gives a loose file, or one inside an archive. The loose one first: the order the app has for every file (user order of
''' 29-dec-2026); the game asks its index of the archives and then the disk (0x1416A88D0). The one owner of that order for the files the app does not list but asks for by name: heel heights,
''' Skyrim's physics XML, LooksMenu's lists.
''' <para>The loose file is looked for on the disk, not in FilesDictionary_class, so one that a mod manager adds, changes or deletes while the app is open counts. Meshes, textures, materials
''' and Fallout 4's .csg do not come through here: the dictionary alone answers for them.</para>
''' <para>ParityGate <c>data-file</c>.</para></summary>
Public NotInheritable Class DataFile
    Private Sub New()
    End Sub

    ''' <summary>The bytes of <paramref name="rel"/> (relative to Data), or Nothing when it is nowhere. <paramref name="dataRoot"/>: the Data asked about; Nothing, the one the dictionary was made
    ''' from. The dictionary answers for that one alone: of another folder, only the disk is read.
    ''' <para>Throws when the file is there and cannot be read. The packed one is not given in place of a loose one that is held by another program: the file of that path is the loose one.</para></summary>
    Public Shared Function ReadBytes(rel As String, Optional dataRoot As String = Nothing) As Byte()
        If String.IsNullOrWhiteSpace(rel) Then Return Nothing
#If DEBUG Then
        ' ParityGate data-file [df-order] directed mutant: what the dictionary knew, before the disk
        If Fo4GBufferConstants.GateMutantOn("data-file-archive-first") Then
            Dim known = FromDictionary(rel, dataRoot)
            If known IsNot Nothing Then Return known
        End If
#End If
        Dim loose = LoosePathOf(rel, dataRoot)
        If loose <> "" AndAlso File.Exists(loose) Then Return File.ReadAllBytes(loose)
        Return FromDictionary(rel, dataRoot)
    End Function

    ''' <summary><see cref="ReadBytes"/> for a reader that goes on without the file: Nothing too when it cannot be read, and the log says so under <paramref name="tag"/>.</summary>
    Public Shared Function TryReadBytes(rel As String, dataRoot As String, tag As String) As Byte()
        Try
            Return ReadBytes(rel, dataRoot)
        Catch ex As Exception
            Dim reason = ex.Message
            Logger.LogLazy(Function() $"[{tag}] could not read '{rel}': {reason}")
            Return Nothing
        End Try
    End Function

    Private Shared Function FromDictionary(rel As String, dataRoot As String) As Byte()
        If Not IsMounted(dataRoot) Then Return Nothing
        Dim entry = FilesDictionary_class.LiveEntryOf(rel)
        If entry Is Nothing Then Return Nothing
        Dim bytes = entry.GetBytes()
        If bytes IsNot Nothing AndAlso bytes.Length > 0 Then Return bytes
        If entry.IsLosseFile Then Return Array.Empty(Of Byte)()
        Throw New IOException($"nothing could be read from {entry.BA2File}")
    End Function

    Private Shared Function LoosePathOf(rel As String, dataRoot As String) As String
        Dim root = If(String.IsNullOrWhiteSpace(dataRoot), FilesDictionary_class.FO4Path, dataRoot)
        Return If(String.IsNullOrWhiteSpace(root), "", Path.Combine(root, rel))
    End Function

    ''' <summary>Is <paramref name="dataRoot"/> the Data the dictionary was made from? Nothing is.</summary>
    Public Shared Function IsMounted(dataRoot As String) As Boolean
        Return String.IsNullOrWhiteSpace(dataRoot) OrElse SameFolder(dataRoot, FilesDictionary_class.FO4Path)
    End Function

    ''' <summary>Do two paths name the same folder? <c>F:/x/Data</c>, as a script writes it, and <c>F:\x\Data\</c> do.</summary>
    Public Shared Function SameFolder(a As String, b As String) As Boolean
        Return String.Equals(a, b, StringComparison.OrdinalIgnoreCase) OrElse String.Equals(CanonicalFolder(a), CanonicalFolder(b), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>A folder's path in one form: whole, with backslashes, without the last one. A path Windows rejects keeps its text, with backslashes.</summary>
    Public Shared Function CanonicalFolder(folder As String) As String
        If String.IsNullOrWhiteSpace(folder) Then Return ""
        Dim t = folder.Trim()
        Try
            t = Path.GetFullPath(t)
        Catch
            t = t.Replace("/"c, "\"c)
        End Try
        Return t.TrimEnd("\"c, "/"c)
    End Function

    ''' <summary>What <see cref="ReadBytes"/> would read now, for whoever keeps something made from it: the loose file's date and length, or the dictionary's entry when there is no loose file
    ''' (FilesDictionary_class.IdentidadDeLectura). A loose file added, changed or deleted changes it.</summary>
    Friend Structure Stamp
        Public LoosePath As String
        Public Loose As FilesDictionary_class.SelloSuelto?
        Public Entry As FilesDictionary_class.IdentidadDeLectura

        Public Shared Function Same(a As Stamp, b As Stamp) As Boolean
            If Not String.Equals(a.LoosePath, b.LoosePath, StringComparison.OrdinalIgnoreCase) Then Return False
            If a.Loose.HasValue OrElse b.Loose.HasValue Then Return FilesDictionary_class.SelloSuelto.Iguales(a.Loose, b.Loose)
            Return FilesDictionary_class.IdentidadDeLectura.Iguales(a.Entry, b.Entry)
        End Function
    End Structure

    Friend Shared Function StampOf(rel As String, Optional dataRoot As String = Nothing) As Stamp
        Dim s As New Stamp()
        s.LoosePath = LoosePathOf(rel, dataRoot)
        If s.LoosePath <> "" Then s.Loose = FilesDictionary_class.SelloSuelto.Leer(s.LoosePath)
        If Not s.Loose.HasValue AndAlso IsMounted(dataRoot) Then s.Entry = FilesDictionary_class.IdentidadDeEntrada(FilesDictionary_class.LiveEntryOf(rel))
        Return s
    End Function
End Class
