using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using ElPrimoInstaller.Components;
using ElPrimoInstaller.Utility;

namespace ElPrimoInstaller.Forms;

internal sealed partial class ScanDialog : CustomForm
{
    private readonly List<(Platform platform, string id, string name)> selected = new();
    private readonly List<(Platform platform, string id, string name, bool alreadySelected)> allChoices = new();

    internal ScanDialog(IWin32Window owner) : base(owner)
    {
        InitializeComponent();
        allCheckBox.Text = L.Get("All", "Todo");
        sortCheckBox.Text = L.Get("Sort", "Ordenar");
        cancelButton.Text = L.Get("Cancel", "Cancelar");
        loadButton.Text = L.Get("Load", "Cargar");
        saveButton.Text = L.Get("Save", "Guardar");
        filterTextBox.PlaceholderText = L.Get("Search...", "Buscar...");
        scanToolTip.SetToolTip(acceptButton, L.Get(
            "Confirm the currently selected games and continue.",
            "Confirma los juegos seleccionados y comienza el escaneo."));
        scanToolTip.SetToolTip(cancelButton, L.Get(
            "Cancel game selection.",
            "Cancela la selección de juegos."));
        scanToolTip.SetToolTip(loadButton, L.Get(
            "Restore the checkboxes to your previously saved game selections.",
            "Restaura la selección de juegos guardada anteriormente."));
        scanToolTip.SetToolTip(saveButton, L.Get(
            "Save the currently selected games so you can load them later.",
            "Guarda la selección actual de juegos para cargarla más adelante."));
        scanToolTip.SetToolTip(allCheckBox, L.Get(
            "Select or deselect all listed games.",
            "Marca o desmarca todos los juegos de la lista."));
        scanToolTip.SetToolTip(sortCheckBox, L.Get(
            "Sort games alphabetically by name.",
            "Ordena los juegos alfabéticamente por nombre."));
        selectionTreeView.TreeViewNodeSorter = sortCheckBox.Checked ? PlatformIdComparer.NodeText : PlatformIdComparer.NodeName;
    }

    internal DialogResult QueryUser(string groupBoxText,
        List<(Platform platform, string id, string name, bool alreadySelected)> potentialChoices,
        out List<(Platform platform, string id, string name)> choices)
    {
        choices = null;
        if (potentialChoices.Count < 1)
            return DialogResult.Cancel;
        groupBox.Text = groupBoxText;
        allCheckBox.Enabled = false;
        acceptButton.Enabled = false;
        selectionTreeView.AfterCheck += OnTreeNodeChecked;
        allChoices.Clear();
        allChoices.AddRange(potentialChoices);
        foreach ((Platform platform, string id, string name, bool alreadySelected) in allChoices)
            if (alreadySelected)
                selected.Add((platform, id, name));
        ApplyFilter();

        if (selected.Count < 1)
            OnLoad(null, null);
        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = selectionTreeView.Nodes.Cast<TreeNode>().All(n => n.Checked);
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
        allCheckBox.Enabled = true;
        acceptButton.Enabled = selected.Count > 0;
        saveButton.Enabled = acceptButton.Enabled;
        loadButton.Enabled = ProgramData.ReadProgramChoices() is not null;
        OnResize(null, null);
        Resize += OnResize;
        choices = selected;
        return ShowDialog();
    }

    private void OnTreeNodeChecked(object sender, TreeViewEventArgs e)
    {
        OnTreeNodeChecked(e.Node);
        acceptButton.Enabled = selected.Count > 0;
        saveButton.Enabled = acceptButton.Enabled;
    }

    private void OnTreeNodeChecked(TreeNode node)
    {
        string id = node.Name;
        Platform platform = (Platform)node.Tag;
        if (node.Checked)
            selected.Add((platform, id, node.Text));
        else
            _ = selected.RemoveAll(s => s.platform == platform && s.id == id);
        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = selectionTreeView.Nodes.Cast<TreeNode>().All(n => n.Checked);
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
    }

    private void OnFilterTextChanged(object sender, EventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string filter = filterTextBox.Text.Trim();
        selectionTreeView.AfterCheck -= OnTreeNodeChecked;
        selectionTreeView.BeginUpdate();
        selectionTreeView.Nodes.Clear();
        bool hasSelections = selected.Count > 0;
        foreach ((Platform platform, string id, string name, bool alreadySelected) in allChoices)
        {
            if (filter.Length > 0 && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                && id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            bool checkedState = hasSelections
                ? selected.Any(s => s.platform == platform && s.id == id)
                : alreadySelected;
            TreeNode node = new() { Tag = platform, Name = id, Text = name, Checked = checkedState };
            _ = selectionTreeView.Nodes.Add(node);
        }
        selectionTreeView.EndUpdate();
        selectionTreeView.AfterCheck += OnTreeNodeChecked;
        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = selectionTreeView.Nodes.Count > 0 && selectionTreeView.Nodes.Cast<TreeNode>().All(n => n.Checked);
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
    }

    private void OnResize(object s, EventArgs e)
        => Text = TextRenderer.MeasureText(Program.ApplicationName, Font).Width > Size.Width - 100
            ? Program.ApplicationNameShort
            : Program.ApplicationName;

    private void OnSortCheckBoxChanged(object sender, EventArgs e)
        => selectionTreeView.TreeViewNodeSorter =
            sortCheckBox.Checked ? PlatformIdComparer.NodeText : PlatformIdComparer.NodeName;

    private void OnAllCheckBoxChanged(object sender, EventArgs e)
    {
        bool shouldCheck = selectionTreeView.Nodes.Cast<TreeNode>().Any(n => !n.Checked);
        selected.Clear();
        foreach (TreeNode node in selectionTreeView.Nodes)
            node.Checked = shouldCheck;

        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = shouldCheck;
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
    }

    private void OnLoad(object sender, EventArgs e)
    {
        List<(Platform platform, string id)> choices = ProgramData.ReadProgramChoices().ToList();
        if (choices.Count < 1)
            return;
        foreach (TreeNode node in selectionTreeView.Nodes)
            node.Checked = choices.Any(n => n.platform == (Platform)node.Tag && n.id == node.Name);
    }

    private void OnSave(object sender, EventArgs e)
    {
        ProgramData.WriteProgramChoices(selectionTreeView.Nodes.Cast<TreeNode>().Where(n => n.Checked)
            .Select(node => ((Platform)node.Tag, node.Name)));
        loadButton.Enabled = ProgramData.ReadProgramChoices() is not null;
    }
}