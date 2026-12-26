namespace AdsKill.Windows;

/// Native, in-memory workspace. Receives only browser-assigned tab serials and
/// a callback selecting an existing tab. Never receives browser documents.
internal sealed class NexusWorkspaceDialog : Form
{
    private sealed record Member(int Id, string Name) { public override string ToString() => Name; }
    private sealed record Entry(NexusGroup.Message Message, string Caption) { public override string ToString() => Caption; }
    private readonly NexusGroup _group;
    private readonly Func<IReadOnlyList<int>> _live;
    private readonly Func<int, bool> _open;
    private readonly int _initialSource;
    private readonly Func<int,object?> _stamp;
    private readonly object? _initialStamp;
    private readonly CheckedListBox _tabs = new() { Width = 650, Height = 85, CheckOnClick = true, AccessibleName = "Schede del gruppo" };
    private readonly ComboBox _member = Choice("Scheda partecipante");
    private readonly ComboBox _source = Choice("Fonte indicata da te");
    private readonly ComboBox _recipient = Choice("Destinatario manuale");
    private readonly ComboBox _alias = Choice("Etichetta locale");
    private readonly TextBox _customLabel = new() { Width = 275, MaxLength = 32, PlaceholderText = "Nome locale (max 32)", AccessibleName = "Etichetta personalizzata" };
    private readonly ComboBox _role = Choice("Tipo messaggio");
    private readonly ComboBox _kind = Choice("Formato messaggio");
    private readonly TextBox _repo = new() { Width = 275, MaxLength = 140, PlaceholderText = "owner/repository", AccessibleName = "Repository esatto" };
    private readonly TextBox _text = new() { Width = 650, Height = 78, Multiline = true, MaxLength = 2000, ScrollBars = ScrollBars.Vertical, AccessibleName = "Contenuto inserito da te" };
    private readonly ListBox _timeline = new() { Width = 650, Height = 110, AccessibleName = "Conversazione locale" };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new(650,0), AccessibleName = "Stato Nexus" };
    private readonly Dictionary<NexusGroup.Scope, CheckBox> _scopes = [];
    private (int Member, string Repo)? _loadedScopes;
    private const string Warning = "Solo contenuto scelto da te. Non inserire credenziali o dati privati. Il copia usa gli appunti di sistema: nessun invio o incollaggio automatico.";

    internal NexusWorkspaceDialog(NexusGroup group, Func<IReadOnlyList<int>> live, Func<int,bool> open, int initialSource, Func<int,object?> stamp)
    {
        _group = group; _live = live; _open = open;
        _initialSource = initialSource; _stamp = stamp; _initialStamp = stamp(initialSource);
        Text = "AIVEXUS Nexus"; Width = 735; Height = 760; MinimumSize = new(700,500);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new(12) };
        Controls.Add(panel);
        panel.Controls.Add(Line("Chat locale · account non collegati. Le etichette sono scelte da te, non identità verificate."));
        panel.Controls.Add(Line("Seleziona fino a 4 schede aperte")); panel.Controls.Add(_tabs);
        panel.Controls.Add(Row(ActionButton("Applica gruppo", ApplyGroup),ActionButton("Svuota gruppo", ClearGroup)));
        panel.Controls.Add(Line("Scheda partecipante · etichetta locale"));
        foreach (var a in Enum.GetValues<NexusGroup.Alias>()) _alias.Items.Add(AliasName(a));
        _alias.SelectedIndex = 0;
        panel.Controls.Add(Row(_member,_alias,ActionButton("Salva etichetta", LabelMember),ActionButton("Apri scheda", OpenMember)));
        panel.Controls.Add(Row(_customLabel,ActionButton("Salva nome personalizzato", LabelCustomMember)));
        panel.Controls.Add(Line("Il nome è solo locale: non usare indirizzi, credenziali o dati privati."));
        panel.Controls.Add(Line("Permessi repository · promemoria locali, nessun accesso GitHub conferito."));
        panel.Controls.Add(Row(_repo,ActionButton("Leggi intenti locali", LoadIntents)));
        foreach (var scope in Enum.GetValues<NexusGroup.Scope>()) {
            _scopes[scope] = new CheckBox { Text = ScopeName(scope), AutoSize = true, Enabled = false };
        }
        panel.Controls.Add(Row(_scopes.Values.Cast<Control>().ToArray()));
        panel.Controls.Add(Row(ActionButton("Salva intenti in memoria", SaveIntents),ActionButton("Revoca tutto", RevokeIntents)));
        panel.Controls.Add(Line("Conversazione (max 20 messaggi · solo memoria)"));
        _role.Items.AddRange(["Tu · messaggio", "Evidenza scelta da te", "Risposta esterna non verificata"]);
        _role.SelectedIndex = 0;
        _kind.Items.AddRange(["Testo", "Link HTTPS pubblico"]);
        _kind.SelectedIndex = 0;
        panel.Controls.Add(Row(_role,_source,_kind)); panel.Controls.Add(Line(Warning)); panel.Controls.Add(_text);
        panel.Controls.Add(Row(ActionButton("Aggiungi alla chat", AddMessage),ActionButton("Svuota chat", ClearChat)));
        panel.Controls.Add(ActionButton("Aggiungi estratto da questa scheda", AddCurrentExcerpt));
        panel.Controls.Add(_timeline);
        panel.Controls.Add(Row(ActionButton("Leggi messaggio", ReadMessage)));
        panel.Controls.Add(Row(_recipient,ActionButton("Inoltra con anteprima", Forward)));
        panel.Controls.Add(Line("AI Coder · canale non collegato. Nessun invio, lettura o scrittura automatica."));
        panel.Controls.Add(_status);
        var close = ActionButton("Chiudi", Close); CancelButton = close;
        panel.Controls.Add(close);
        _member.SelectedIndexChanged += (_,_) => MemberChanged();
        _repo.TextChanged += (_,_) => ResetScopes();
        _role.SelectedIndexChanged += (_,_) => _source.Enabled = _role.SelectedIndex != 0;
        _source.Enabled = false;
        RefreshGroup();
    }

    private static ComboBox Choice(string label) => new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = label };
    private static Label Line(string text) => new() { Text = text, AutoSize = true, MaximumSize = new(650,0), Margin = new(3,8,3,3) };
    private static Button ActionButton(string text, Action action) {
        var b = new Button {Text = text, AutoSize = true}; b.Click += (_,_) => action(); return b;
    }
    private static FlowLayoutPanel Row(params Control[] controls) {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new(660,0), Margin = new(0) };
        row.Controls.AddRange(controls); return row;
    }
    private static string AliasName(NexusGroup.Alias alias) => alias switch {
        NexusGroup.Alias.None => "Nessuna etichetta", NexusGroup.Alias.Dudu => "Dudù",
        NexusGroup.Alias.AiCoder => "AI Coder", NexusGroup.Alias.GitHub => "GitHub",
        NexusGroup.Alias.WhatsApp => "WhatsApp", NexusGroup.Alias.YouTube => "YouTube", _ => alias.ToString()
    };
    private static string ScopeName(NexusGroup.Scope scope) => scope switch {
        NexusGroup.Scope.AuditRead => "Lettura / audit", NexusGroup.Scope.Propose => "Proporre modifiche",
        NexusGroup.Scope.BranchPr => "Branch / PR", _ => "Merge"
    };
    private static string LabelSuffix(NexusGroup.Alias alias, string custom) =>
        custom.Length != 0 ? " · " + custom : alias == NexusGroup.Alias.None ? "" : " · " + AliasName(alias);
    private string NameFor(int id) => "Scheda " + id +
        LabelSuffix(_group.Label(id), _group.CustomLabel(id));
    private int? Selected(ComboBox box) => (box.SelectedItem as Member)?.Id;
    private void Notice(string message) => _status.Text = message;
    private void Info(string text) => MessageBox.Show(this,text,"AIVEXUS Nexus",MessageBoxButtons.OK,MessageBoxIcon.Information);
    private void RefreshGroup()
    {
        var live = _live();
        var ids = _group.Participants(live);
        _tabs.Items.Clear();
        foreach (var id in live) _tabs.Items.Add(new Member(id,NameFor(id)),ids.Contains(id));
        foreach(var box in new[] {_member,_source,_recipient}) {
            box.Items.Clear();
            foreach(var id in ids) box.Items.Add(new Member(id,NameFor(id)));
            box.SelectedIndex = -1;
        }
        MemberChanged();
        RefreshTimeline();
    }
    private void ApplyGroup()
    {
        var chosen = _tabs.CheckedItems.Cast<Member>().Select(m=>m.Id).ToArray();
        if (!_group.Select(chosen,_live())) { Info("Massimo 4 schede aperte. Riprova."); return; }
        RefreshGroup(); Notice("Gruppo locale aggiornato.");
    }
    private void ClearGroup()
    {
        if (MessageBox.Show(this,"Svuotare gruppo e messaggi locali?","AIVEXUS Nexus",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _group.Clear(); _text.Clear(); _repo.Clear(); _customLabel.Clear(); RefreshGroup(); Notice("Gruppo svuotato.");
    }
    private void LabelMember()
    {
        if (Selected(_member) is not int id || _alias.SelectedIndex < 0 ||
            !_group.SetLabel(id,(NexusGroup.Alias)_alias.SelectedIndex,_live())) { Info("Scegli una scheda del gruppo."); return; }
        RefreshGroup(); Notice("Etichetta locale salvata; identità non verificata.");
    }
    private void LabelCustomMember()
    {
        if (Selected(_member) is not int id || !_group.SetCustomLabel(id,_customLabel.Text,_live())) {
            Info("Scegli una scheda e un nome locale valido (max 32, senza URL, email, credenziali o caratteri di controllo).");
            return;
        }
        RefreshGroup(); Notice("Nome locale salvato; identità non verificata.");
    }
    private void MemberChanged()
    {
        ResetScopes();
        var id = Selected(_member);
        _customLabel.Text = id is int member ? _group.CustomLabel(member) : "";
        _alias.SelectedIndex = id is int tab ? (int)_group.Label(tab) : 0;
    }
    private void OpenMember()
    {
        if (Selected(_member) is not int id || !_group.Participants(_live()).Contains(id) || !_open(id)) {
            Info("Scegli una scheda ancora aperta."); return;
        }
        Close();
    }
    private void ResetScopes()
    {
        _loadedScopes = null;
        foreach(var check in _scopes.Values) { check.Checked = false; check.Enabled = false; }
    }
    private bool ReadIntentTarget(out int member,out string repo)
    {
        member = Selected(_member) ?? 0; repo = _repo.Text.Trim();
        return _group.Participants(_live()).Contains(member) && NexusGroup.RepositoryValid(repo);
    }
    private void LoadIntents()
    {
        ResetScopes();
        if (!ReadIntentTarget(out var member,out var repo)) { Info("Scegli scheda e repository esatto owner/repository."); return; }
        _loadedScopes = (member,repo.ToLowerInvariant());
        foreach(var (scope,check) in _scopes) { check.Checked = _group.HasIntent(member,repo,scope,_live()); check.Enabled = true; }
        Notice("Solo intenzioni locali; nessun grant GitHub.");
    }
    private void SaveIntents()
    {
        if (!ReadIntentTarget(out var member,out var repo) ||
            _loadedScopes != (member,repo.ToLowerInvariant())) { Info("Prima leggi gli intenti per questa scheda e repository."); return; }
        if (!_group.ReplaceIntents(member,repo,_scopes.Where(p=>p.Value.Checked).Select(p=>p.Key),_live())) { Info("Limite locale o scheda assente."); return; }
        Notice("Intenzioni salvate solo in memoria.");
    }
    private void RevokeIntents()
    {
        if (!ReadIntentTarget(out var member,out var repo)) { Info("Scegli scheda e repository esatto."); return; }
        _group.RevokeIntents(member,repo,_live()); LoadIntents(); Notice("Intenzioni locali revocate.");
    }
    private static string MessageOrigin(NexusGroup.Message message) =>
        message.Role == NexusGroup.Role.Owner ? "Tu" :
        "Scheda " + message.Source + LabelSuffix(message.Label, message.CustomLabel) +
        (message.Role == NexusGroup.Role.External ? " · risposta copiata da te (non verificata)" : " · evidenza scelta da te");

    private void RefreshTimeline()
    {
        _timeline.Items.Clear();
        foreach(var message in _group.Messages) {
            var origin = MessageOrigin(message);
            var excerpt = message.Payload.Replace('\n',' ').Replace('\r',' ');
            if (excerpt.Length > 120) excerpt = excerpt[..120] + "…";
            _timeline.Items.Add(new Entry(message,origin + ": " + excerpt));
        }
    }
    private void AddMessage()
    {
        var role = _role.SelectedIndex switch { 0 => NexusGroup.Role.Owner, 1 => NexusGroup.Role.Evidence, _ => NexusGroup.Role.External };
        var source = role == NexusGroup.Role.Owner ? 0 : Selected(_source) ?? 0;
        if (_group.Add(role,source,(NexusGroup.Kind)_kind.SelectedIndex,_text.Text,_live()) is null) {
            Info("Contenuto non idoneo, limite raggiunto o scheda assente."); return;
        }
        _text.Clear(); RefreshTimeline(); Notice("Messaggio locale aggiunto.");
    }
    private void AddCurrentExcerpt()
    {
        if (_group.BeginExcerpt(_initialSource,_live()) is not { } source ||
            _initialStamp is null || !ReferenceEquals(_initialStamp,_stamp(_initialSource))) {
            Info("Scheda fuori dal gruppo o cambiata. Riapri Nexus dalla scheda scelta."); return;
        }
        using var dialog = new Form { Text = "Estratto manuale — " + NameFor(_initialSource),
            Width = 620, Height = 410, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var note = new Label { Text = "Incolla o scrivi soltanto ciò che hai scelto. Gruppo locale: nessun accesso repository o account conferito. " + Warning,
            Dock = DockStyle.Top, Height = 94 };
        var input = new TextBox { Dock = DockStyle.Fill, Multiline = true, MaxLength = 2000,
            ScrollBars = ScrollBars.Vertical, AccessibleName = "Estratto scelto da te" };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var cancel = new Button { Text = "Annulla", AutoSize = true, DialogResult = DialogResult.Cancel };
        var confirm = new Button { Text = "Aggiungi alla chat", AutoSize = true, DialogResult = DialogResult.OK };
        buttons.Controls.Add(cancel); buttons.Controls.Add(confirm);
        dialog.Controls.Add(input); dialog.Controls.Add(note); dialog.Controls.Add(buttons); dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var added = _group.AddExcerpt(source,input.Text,
            ReferenceEquals(_initialStamp,_stamp(_initialSource)),_live());
        input.Clear();
        if (added is null) { Info("Estratto non aggiunto: fonte cambiata o contenuto non idoneo."); return; }
        RefreshTimeline(); Notice("Estratto locale aggiunto alla chat.");
    }
    private void ClearChat()
    {
        if (MessageBox.Show(this,"Svuotare i messaggi locali?","AIVEXUS Nexus",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _group.ClearMessages(); _text.Clear(); RefreshTimeline(); Notice("Chat svuotata.");
    }
    // Reading does not choose a recipient, construct a preview, copy, or
    // invoke the browser callback. Preserve the provenance snapshot.
    private void ReadMessage()
    {
        if (_timeline.SelectedItem is not Entry entry ||
            !_group.Messages.Any(m => m.Id == entry.Message.Id)) {
            Info("Scegli un messaggio."); return;
        }
        var message = entry.Message;
        using var dialog = new Form { Text = "Messaggio locale", Width = 620, Height = 430,
            MinimumSize = new(420,260), StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var origin = new Label { Text = MessageOrigin(message), Dock = DockStyle.Top, Height = 46, UseMnemonic = false };
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new(12) };
        var detail = new Label { Text = message.Payload, UseMnemonic = false, AutoSize = true,
            MaximumSize = new(550,0), AccessibleName = "Contenuto completo del messaggio" };
        scroll.Resize += (_,_) => detail.MaximumSize = new(Math.Max(180, scroll.ClientSize.Width - 36),0);
        scroll.Controls.Add(detail);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var close = new Button { Text = "Chiudi", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(close);
        dialog.Controls.Add(scroll); dialog.Controls.Add(origin); dialog.Controls.Add(buttons); dialog.CancelButton = close;
        dialog.ShowDialog(this);
    }

    private void Forward()
    {
        if (_timeline.SelectedItem is not Entry entry || Selected(_recipient) is not int recipient ||
            _group.Forward(entry.Message.Id,recipient,_live()) is not { } preview) {
            Info("Scegli messaggio e destinatario aperto."); return;
        }
        var recipientStamp = _stamp(recipient);
        if (recipientStamp is null) return;
        using var dialog = new Form { Text = "Anteprima → " + NameFor(recipient), Width = 620, Height = 430,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var note = new Label { Text = Warning, Dock = DockStyle.Top, Height = 66 };
        var payload = new TextBox { Text = preview.Payload, Dock = DockStyle.Fill, Multiline = true,
            ReadOnly = true, ShortcutsEnabled = false, ScrollBars = ScrollBars.Vertical, AccessibleName = "Contenuto esatto da copiare" };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var cancel = new Button { Text = "Annulla", AutoSize = true, DialogResult = DialogResult.Cancel };
        var confirm = new Button { Text = "Copia e apri scheda", AutoSize = true, DialogResult = DialogResult.OK };
        buttons.Controls.Add(cancel); buttons.Controls.Add(confirm);
        dialog.Controls.Add(payload); dialog.Controls.Add(note); dialog.Controls.Add(buttons); dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!_group.StillCurrent(preview,_live()) || !ReferenceEquals(recipientStamp,_stamp(recipient))) {
            Info("Scheda destinataria cambiata: scegli di nuovo."); return;
        }
        // No clipboard read or paste. The owner performs any submission.
        try { Clipboard.SetText(preview.Payload); }
        catch (System.Runtime.InteropServices.ExternalException) { Info("Appunti non disponibili. Nessuna scheda aperta."); return; }
        if (_open(recipient)) { Notice("Copiato. Incolla tu, se vuoi."); Close(); }
        else Info("Copiato localmente; scheda non più aperta.");
    }
}
