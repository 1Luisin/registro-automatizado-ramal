using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class ContactsViewModel(ITelefoniaFacade facade) : OperationPageViewModel
{
    [ObservableProperty] private string? _searchText;
    [ObservableProperty] private ContactItem? _selectedContact;
    [ObservableProperty] private string _extension = string.Empty;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _department;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private bool _isActive = true;

    public override string Title => "Contatos";
    public ObservableCollection<ContactItem> Contacts { get; } = [];

    public override Task RefreshAsync(CancellationToken cancellationToken = default)
        => RunBusyAsync(() => LoadAsync(SelectedContact?.Id, cancellationToken));

    private async Task LoadAsync(Guid? selectedId, CancellationToken cancellationToken = default)
    {
        var contacts = await facade.SearchContactsAsync(SearchText, cancellationToken);
        Contacts.Clear();
        foreach (var contact in contacts)
        {
            Contacts.Add(contact);
        }

        SelectedContact = Contacts.FirstOrDefault(item => item.Id == selectedId) ?? Contacts.FirstOrDefault();
    }

    [RelayCommand]
    private Task SearchAsync() => RefreshAsync();

    [RelayCommand]
    private void NewContact()
    {
        SelectedContact = null;
        Extension = string.Empty;
        Name = string.Empty;
        Department = string.Empty;
        Notes = string.Empty;
        IsActive = true;
    }

    [RelayCommand]
    private Task SaveAsync() => RunBusyAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(Extension) || string.IsNullOrWhiteSpace(Name))
        {
            throw new InvalidOperationException("Ramal/número e nome são obrigatórios.");
        }

        var saved = await facade.SaveContactAsync(new ContactItem(
            SelectedContact?.Id ?? Guid.Empty,
            Extension.Trim(), Name.Trim(), Department?.Trim(), Notes?.Trim(), IsActive));
        StatusMessage = "Contato salvo com sucesso.";
        await LoadAsync(saved.Id);
    });

    [RelayCommand]
    private async Task DeactivateAsync()
    {
        if (SelectedContact is null || MessageBox.Show(
                $"Desativar o contato {SelectedContact.Name}?",
                "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var contactId = SelectedContact.Id;
        await RunBusyAsync(async () =>
        {
            await facade.DeactivateContactAsync(contactId);
            StatusMessage = "Contato desativado.";
            await LoadAsync(null);
        });
    }

    partial void OnSelectedContactChanged(ContactItem? value)
    {
        if (value is null)
        {
            return;
        }

        Extension = value.Extension;
        Name = value.Name;
        Department = value.Department;
        Notes = value.Notes;
        IsActive = value.IsActive;
    }
}
