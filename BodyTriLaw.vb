Imports NiflySharp.Blocks

''' <summary>THE .tri OF BODY MORPHS A NIF DECLARES: its BODYTRI extra data, as each game's plugin reads it - the one seat of both apps (27-dec-2026; it was
''' NPC Manager's MeshPathHelpers.ScanBodyTriAnywhere / ReadBodyTriPath):
''' <list type="bullet">
''' <item>Fallout 4, F4EE BodyMorphProcessor::Process (BodyMorphInterface.cpp:1350-1396): GetExtraData("BODYTRI") on the loaded model's root and nowhere
''' else (Nifcontent_Class_Manolo.ExtraDataDeRaizCargada), cast to NiStringExtraData.</item>
''' <item>Skyrim SE, skee64 MorphCache::ApplyMorphs (BodyMorphInterface.cpp:690-709): VisitObjects from the root - the loaded scene's objects in pre-order,
''' not the file's block order - and the first object whose BODYTRI is a NiStringExtraData whose TRI its cache holds after CacheFile (:700-706, :791); one
''' that does not load leaves the walk going on (Nifcontent_Class_Manolo.PrimeraExtraDataDeEscenaCargada).</item>
''' </list>
''' BodySlide writes it accordingly: on the root for Fallout 4, on a shape for Skyrim (BodySlideApp.cpp, AddTriData).</summary>
Public NotInheritable Class BodyTriLaw
    Private Sub New()
    End Sub

    ''' <summary>What a NIF declares.</summary>
    Public Structure Declarado
        ''' <summary>The path as the NIF stores it (relative to meshes\ or not: FO4UnifiedMaterial_Class.CorrectMeshPath gives its key); Nothing = it declares
        ''' none. When none of the declared ones loads, the first.</summary>
        Public Ruta As String
        ''' <summary>Its .tri loads (the caller's test): the one the game applies.</summary>
        Public Carga As Boolean
        ''' <summary>The object that carries the one that loads, or the root (diagnostics), and the extra data.</summary>
        Public Objeto As NiObjectNET
        Public Dato As NiStringExtraData
    End Structure

    ''' <summary>What <paramref name="nif"/> declares, read as the plugin of its game (<paramref name="isSse"/>); <paramref name="triCarga"/>: does the .tri of a
    ''' stored path load.</summary>
    Public Shared Function De(nif As Nifcontent_Class_Manolo, isSse As Boolean, triCarga As Func(Of String, Boolean)) As Declarado
        If nif?.Blocks Is Nothing Then Return Nothing
        If Not isSse Then Return DeLaRaiz(nif, triCarga)
        Dim primera As NiExtraData = Nothing
        Dim hallada = nif.PrimeraExtraDataDeEscenaCargada(Nombre,
            Function(ed)
                Dim ruta = RutaDe(ed)
                If ruta Is Nothing Then Return False
                If triCarga(ruta) Then Return True
                If primera Is Nothing Then primera = ed
                Return False
            End Function)
        If hallada.Dato IsNot Nothing Then Return Hecho(hallada.Objeto, hallada.Dato, True)
        Return If(primera Is Nothing, Nothing, Hecho(Nothing, primera, False))
    End Function

    ''' <summary>What the loaded model's root alone declares (Fallout 4's reading).</summary>
    Public Shared Function DeLaRaiz(nif As Nifcontent_Class_Manolo, triCarga As Func(Of String, Boolean)) As Declarado
        Dim ed = nif?.ExtraDataDeRaizCargada(Nombre), ruta = RutaDe(ed)
        If ruta Is Nothing Then Return Nothing
        Return Hecho(TryCast(GameAttachLaw.LoaderKeptRoot(nif), NiObjectNET), ed, triCarga(ruta))
    End Function

    ''' <summary>The path a BODYTRI extra data stores; Nothing for another class (the plugins' ni_cast) and for an empty text, which names no file.</summary>
    Public Shared Function RutaDe(ed As NiExtraData) As String
        Dim s = TryCast(ed, NiStringExtraData)?.StringData?.String
        Return If(String.IsNullOrEmpty(s), Nothing, s)
    End Function

    Private Shared Function Hecho(objeto As NiObjectNET, ed As NiExtraData, carga As Boolean) As Declarado
        Return New Declarado With {.Ruta = RutaDe(ed), .Carga = carga, .Objeto = objeto, .Dato = DirectCast(ed, NiStringExtraData)}
    End Function

    Public Const Nombre As String = "BODYTRI"
End Class
