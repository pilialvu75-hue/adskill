namespace AdsKill.Windows;

// Local archive preparation only, no browser automation or transfer.
internal static class NexusLocalContextDialog
{
    private sealed record FileRow(NexusLocalContextArchive.PreviewEntry Entry) {
        public override string ToString()=> (Entry.Selected?"VERIFICATO ":"ESCLUSO ")+
            Entry.Path+" · "+Entry.Bytes+" B · "+Entry.BlobSha+
            (Entry.Selected?"":" · dimensione/motivo dichiarati: "+Entry.ExcludedReason);
    }
    private static Label Line(string text)=>new(){Text=text,AutoSize=true,UseMnemonic=false,
        MaximumSize=new(650,0),Margin=new(3,8,3,3)};
    private static TextBox Input(string name,int max)=>new(){Width=640,MaxLength=max+1,
        PlaceholderText=name,AccessibleName=name};
    private static Button Button(string text)=>new(){Text=text,AutoSize=true};
    private static FlowLayoutPanel Row(params Control[] controls) {
        var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,MaximumSize=new(660,0)};
        row.Controls.AddRange(controls);return row;
    }
    internal static void Open(Form owner,Func<NexusLocalContextArchive.Identity?> nativeCurrent,string? suggestedRepository) {
        using var form=new Form{Text="Nexus · contesto repository offline",Width=735,Height=820,
            MinimumSize=new(700,500),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,
            WrapContents=false,Padding=new(12)};
        form.Controls.Add(panel);
        panel.Controls.Add(Line("Seleziona un ZIP preparato per la revisione del proprietario, non un archivio qualsiasi. "
            +"Verifichiamo il contenuto locale; nessuna rete, nessun accesso account, nessuna copia/incollaggio o invio."));
        var anchor=nativeCurrent();
        var useNative=new CheckBox{Text="Usa il tree dell'inventario già verificato (un solo ZIP)",AutoSize=true,
            Enabled=anchor is not null,Checked=anchor is not null};
        panel.Controls.Add(useNative);
        var repo=Input("Repository pubblico owner/repository",140);
        var commit=Input("Commit esatto (40 caratteri esadecimali)",40);
        var tree=Input("Tree SHA esatto (40 caratteri esadecimali)",40);
        if(NexusGroup.RepositoryValid(suggestedRepository))repo.Text=suggestedRepository!;
        panel.Controls.Add(Line("Identità pubblica selezionata:"));panel.Controls.Add(repo);panel.Controls.Add(commit);panel.Controls.Add(tree);
        string? archivePath=null,manifestPath=null;
        var archiveStatus=Line("Nessun ZIP selezionato.");
        var manifestStatus=Line("Manifesto indipendente non selezionato.");
        var chooseArchive=Button("Scegli ZIP di revisione");
        var chooseManifest=Button("Scegli manifesto pubblico separato (JSON)");
        panel.Controls.Add(Row(chooseArchive,archiveStatus));panel.Controls.Add(Row(chooseManifest,manifestStatus));
        var info=Line("");panel.Controls.Add(info);
        var consent=new CheckBox{Text="Confermo repository pubblico e commit/tree esatti, solo materiale da rivedere.",AutoSize=true};
        panel.Controls.Add(consent);
        var inspect=Button("Verifica archivio e apri anteprima");
        var status=Line("Nessuna verifica eseguita.");status.AccessibleName="Esito verifica contesto offline";
        panel.Controls.Add(Row(inspect));panel.Controls.Add(status);
        var list=new ListBox{Width=650,Height=170,HorizontalScrollbar=true,IntegralHeight=false,
            AccessibleName="File verificati ed esclusi del contesto"};
        panel.Controls.Add(list);
        var preview=new TextBox{Width=650,Height=130,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,
            WordWrap=false,AccessibleName="Anteprima locale file selezionato"};
        panel.Controls.Add(preview);
        var reviewed=new CheckBox{Text="Ho esaminato la selezione e voglio preparare la cartella locale (nessun invio).",
            AutoSize=true,Enabled=false};panel.Controls.Add(reviewed);
        var export=Button("Esporta in nuova cartella locale");export.Enabled=false;
        var exportTxt=Button("Esporta indice + pacchetti TXT (chat)");exportTxt.Enabled=false;
        var close=Button("Annulla / chiudi");close.Click+=(_,_)=>form.Close();form.CancelButton=close;
        panel.Controls.Add(Row(export,exportTxt,close));
        var openTxt=Button("Apri cartella TXT");openTxt.Enabled=false;
        var copyTxt=Button("Copia istruzioni TXT");copyTxt.Enabled=false;
        panel.Controls.Add(Row(openTxt,copyTxt));
        panel.Controls.Add(Line("Azioni locali esplicite dopo verifica dei TXT: aprire la cartella o copiare solo le istruzioni. Nessun allegato o invio automatico."));
        panel.Controls.Add(Line("Dopo l'esportazione, controlla il contenuto e seleziona manualmente solo import-folder "
            +"nell'interfaccia ufficiale ChatGPT/Gemini, se disponibile per il tuo account. "
            +"Il receipt rimane fuori dalla cartella da importare. Non garantiamo limiti, disponibilità o analisi esterna."));
        panel.Controls.Add(Line("Alternativa TXT: indice + tutti i pacchetti numerati nello stesso prompt manuale. "
            +"Massimo 1 MB per allegato, 8 pacchetti dati più indice. Se non entra tutto, rifiuto senza omissioni. "
            +"Non è un conteggio token: il provider può leggere solo parte del contesto. Controlla contenuto e nomi dei file esclusi prima di inviare; nessuna garanzia di assenza di segreti."));
        using var cancelSource=new CancellationTokenSource();
        var token=cancelSource.Token;
        NexusLocalContextArchive? verified=null;
        bool busy=false;
        NexusLocalContextArchive.AuditExportReceipt? lastTxtReceipt=null;
        long handoffRevision=0;
        void InvalidateHandoff() {
            handoffRevision++;
            lastTxtReceipt=null;openTxt.Enabled=copyTxt.Enabled=false;
        }
        void UpdateHandoff() {
            openTxt.Enabled=copyTxt.Enabled=lastTxtReceipt is not null&&!busy&&reviewed.Checked&&consent.Checked;
        }
        bool Visible()=>!form.IsDisposed&&!form.Disposing&&form.Visible&&!token.IsCancellationRequested;
        bool AnchorStillCurrent(NexusLocalContextArchive.Identity expected) =>
            !useNative.Checked||nativeCurrent()==expected;
        void SyncInputs() {
            if(useNative.Checked&&anchor is not null) {
                repo.Text=anchor.Repository;commit.Text=anchor.Commit;tree.Text=anchor.TreeSha;
                info.Text="Tree acquisito dall'inventario Nexus ancora valido; non deriva dal ZIP. "
                    +"Il receipt ricostruirà il tree completo; se non corrisponde è necessario il manifesto separato.";
            } else {
                info.Text="Ottieni il manifesto Git tree ricorsivo separatamente dal ZIP, dalla fonte pubblica ufficiale "
                    +"per il commit/tree indicato. È un riferimento scelto da te, non una verifica di accesso online. "
                    +"Il solo receipt dentro il ZIP non basta.";
            }
            repo.ReadOnly=tree.ReadOnly=commit.ReadOnly=useNative.Checked;
            chooseManifest.Enabled=!useNative.Checked&&!busy&&verified is null;
        }
        void SelectFile(bool manifest) {
            using var picker=new OpenFileDialog{CheckFileExists=true,Multiselect=false,ValidateNames=true,
                Filter=manifest?"Manifesto JSON|*.json":"Archivio di revisione ZIP|*.zip"};
            if(picker.ShowDialog(form)!=DialogResult.OK)return;
            InvalidateHandoff();
            if(manifest){manifestPath=picker.FileName;manifestStatus.Text=Path.GetFileName(manifestPath);}
            else {archivePath=picker.FileName;archiveStatus.Text=Path.GetFileName(archivePath);}
        }
        chooseArchive.Click+=(_,_)=>SelectFile(false);
        chooseManifest.Click+=(_,_)=>SelectFile(true);
        useNative.CheckedChanged+=(_,_)=>{InvalidateHandoff();SyncInputs();};
        repo.TextChanged+=(_,_)=>InvalidateHandoff();
        commit.TextChanged+=(_,_)=>InvalidateHandoff();
        tree.TextChanged+=(_,_)=>InvalidateHandoff();
        consent.CheckedChanged+=(_,_)=>InvalidateHandoff();
        list.SelectedIndexChanged+=(_,_)=>{
            InvalidateHandoff();preview.Clear();
            if(verified is not null&&list.SelectedItem is FileRow row) {
                preview.Text=row.Entry.Selected?verified.ReadPreview(row.Entry.Path):
                    "Contenuto escluso non disponibile. Motivo dichiarato nel receipt, non prova del suo contenuto.";
            }
        };
        reviewed.CheckedChanged+=(_,_)=>{
            InvalidateHandoff();
            export.Enabled=exportTxt.Enabled=reviewed.Checked&&verified is not null&&!busy;
        };
        form.FormClosing+=(_,_)=>{InvalidateHandoff();cancelSource.Cancel();};
        inspect.Click+=async (_,_)=>{
            if(busy||verified is not null)return;
            var id=new NexusLocalContextArchive.Identity(repo.Text.Trim(),commit.Text.Trim(),tree.Text.Trim());
            if(!consent.Checked||archivePath is null||(!useNative.Checked&&manifestPath is null)||
                (useNative.Checked&&(!AnchorStillCurrent(id)||anchor!=id))) {
                status.Text="Conferma identità, ZIP e albero da inventario valido o manifesto indipendente.";return;
            }
            // Freeze precisely the files explicitly chosen by the owner.
            var zip=archivePath;var manifest=manifestPath;bool native=useNative.Checked;
            busy=true;inspect.Enabled=chooseArchive.Enabled=chooseManifest.Enabled=useNative.Enabled=consent.Enabled=false;
            repo.ReadOnly=commit.ReadOnly=tree.ReadOnly=true;
            status.Text="Verifica locale in corso…";
            try {
                var result=await Task.Run(()=>{
                    using var stream=NexusLocalContextArchive.OpenSelectedInput(zip);
                    using var meta=native?null:NexusLocalContextArchive.OpenSelectedInput(manifest!);
                    return NexusLocalContextArchive.Inspect(stream,meta,id,true,native,token);
                },token);
                if(!Visible())return;
                if(native&&!AnchorStillCurrent(id)){status.Text="Inventario scaduto; riapri e conferma.";return;}
                verified=result;
                status.Text=result.Snapshot.Repository+" · commit "+result.Snapshot.Commit+"\nTree "+result.Snapshot.TreeSha+
                    "\n"+result.SelectedCount+" file selezionati verificati · "+result.SelectedBytes+" byte · "+
                    (result.Entries.Count-result.SelectedCount)+" esclusi (contenuti esclusi non verificati qui). "+
                    "Nessun invio o audit esterno dimostrato.";
                foreach(var entry in result.Entries)list.Items.Add(new FileRow(entry));
                reviewed.Enabled=true;
            } catch(NexusLocalContextArchive.Rejected ex) {
                if(Visible())status.Text="Verifica rifiutata: "+ex.Message;
            } catch(OperationCanceledException) {
                if(Visible())status.Text="Verifica annullata.";
            } catch {
                if(Visible())status.Text="Verifica non riuscita. Controlla ZIP, manifesto, formato e file locali.";
            } finally {
                if(Visible()) {
                    busy=false;
                    if(verified is null) {
                        inspect.Enabled=chooseArchive.Enabled=consent.Enabled=true;
                        useNative.Enabled=anchor is not null;SyncInputs();
                    }
                }
            }
        };
        async Task ExportSelected(bool textPack) {
            if(busy)return;
            InvalidateHandoff();
            long exportRevision=handoffRevision;
            if(verified is null||!reviewed.Checked||!AnchorStillCurrent(verified.Snapshot)) {
                if(Visible())status.Text="Anteprima o inventario non più valido.";return;
            }
            using var folder=new FolderBrowserDialog{Description="Scegli cartella padre locale NON sincronizzata per la NUOVA cartella di contesto",ShowNewFolderButton=false};
            if(folder.ShowDialog(form)!=DialogResult.OK)return;
            if(MessageBox.Show(form,(textPack?"Creare indice + pacchetti TXT con tutti i file selezionati? "
                :"Creare una nuova cartella locale con soli file verificati? ")
                +"Non verrà aperto né caricato nulla presso un provider. Non scegliere cartelle sincronizzate: l'app non controlla programmi di sync del PC.","AIVEXUS Nexus",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(exportRevision!=handoffRevision||!reviewed.Checked||!consent.Checked||!AnchorStillCurrent(verified.Snapshot)||!Visible())return;
            var exact=verified;string parent=folder.SelectedPath;
            busy=true;export.Enabled=exportTxt.Enabled=reviewed.Enabled=false;status.Text="Esportazione locale in corso…";
            try {
                NexusLocalContextArchive.AuditExportReceipt? receipt=null;
                string path;
                if(textPack) {
                    receipt=await Task.Run(()=>exact.ExportAuditPackReceipt(parent,true,token),token);
                    path=receipt.DirectoryPath;
                } else path=await Task.Run(()=>exact.Export(parent,true,token),token);
                if(!Visible())return;
                if(receipt is not null&&exportRevision==handoffRevision&&reviewed.Checked&&consent.Checked&&AnchorStillCurrent(exact.Snapshot))
                    lastTxtReceipt=receipt;
                status.Text="Cartella locale pronta: "+path+(textPack?"\nControlla e allega manualmente context-index.txt e TUTTI i context-part-*.txt nello stesso prompt. Nessun invio eseguito.":"\nControlla i file e seleziona solo import-folder per un eventuale import manuale. Nessun invio eseguito.");
                MessageBox.Show(form,"Cartella preparata e verificata:\n"+path+"\n\nNon è stato inviato nulla.","AIVEXUS Nexus",MessageBoxButtons.OK,MessageBoxIcon.Information);
            } catch(NexusLocalContextArchive.Rejected ex) {
                if(Visible())status.Text="Esportazione rifiutata: "+ex.Message+" Non importare eventuali cartelle .incomplete.";
            } catch(OperationCanceledException) {
                if(Visible())status.Text="Esportazione annullata. Non importare eventuali cartelle .incomplete.";
            } catch {
                if(Visible())status.Text="Esportazione non completata. Non importare eventuali cartelle .incomplete.";
            } finally {
                if(Visible()){busy=false;reviewed.Enabled=true;export.Enabled=exportTxt.Enabled=reviewed.Checked;UpdateHandoff();}
            }
        }
        async Task Handoff(bool copy) {
            var receipt=lastTxtReceipt;
            if(busy||receipt is null||verified?.Snapshot!=receipt.Identity||!reviewed.Checked||!consent.Checked||
                !AnchorStillCurrent(receipt.Identity)||!Visible()) {
                InvalidateHandoff();return;
            }
            busy=true;UpdateHandoff();export.Enabled=exportTxt.Enabled=reviewed.Enabled=false;
            try {
                await Task.Run(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(receipt,token),token);
                if(!Visible())return;
                if(lastTxtReceipt!=receipt||!reviewed.Checked||!consent.Checked||!AnchorStillCurrent(receipt.Identity)) {
                    InvalidateHandoff();return;
                }
                if(copy) {
                    Clipboard.SetText("Controlla i contenuti. Allega manualmente context-index.txt e tutti i "+(receipt.Files.Count-1)+
                        " context-part numerati nello stesso prompt. Nessun invio automatico; verifica che il provider legga tutti gli allegati.");
                    status.Text="Istruzioni copiate negli appunti (nessun contenuto sorgente copiato).";
                } else {
                    if(!OperatingSystem.IsWindows()||HostsElevation.IsElevated()) {
                        status.Text="Apertura cartella non consentita da un processo elevato.";return;
                    }
                    using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                        FileName=receipt.DirectoryPath,UseShellExecute=true
                    });
                    if(process is null) {
                        InvalidateHandoff();status.Text="Apertura cartella non confermata dal sistema. Ripeti esportazione.";return;
                    }
                    status.Text="Apertura cartella richiesta al sistema; nessun invio.";
                }
            } catch {
                if(Visible()) {
                    InvalidateHandoff();
                    status.Text=copy?"Copia non eseguita: verifica dei TXT o appunti non disponibili. Ripeti esportazione.":
                        "Apertura non eseguita: verifica dei TXT o apertura non disponibile. Ripeti esportazione.";
                }
            } finally {
                if(Visible()){busy=false;reviewed.Enabled=true;export.Enabled=exportTxt.Enabled=reviewed.Checked;UpdateHandoff();}
            }
        }
        openTxt.Click+=async (_,_)=>await Handoff(false);
        copyTxt.Click+=async (_,_)=>await Handoff(true);
        export.Click+=async (_,_)=>await ExportSelected(false);
        exportTxt.Click+=async (_,_)=>await ExportSelected(true);
        SyncInputs();
        form.ShowDialog(owner);
    }
}
