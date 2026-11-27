using System;
using AMIShootingSimulation.Core;
using AMIShootingSimulation.Persistence;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    /// <summary>
    /// Presents and handles the in-app MySQL connection configuration modal
    /// (Host, Port, Database, Username, Password, Test Connection, Save &amp; Apply).
    /// </summary>
    public sealed class DbSettingsPresenter
    {
        private readonly SessionManager _sessionManager;

        private VisualElement _boundRoot;
        private VisualElement _modal;
        private Button _openTopButton;
        private Button _openBannerButton;
        private Button _closeButton;
        private Button _testButton;
        private Button _saveButton;

        private TextField _hostInput;
        private TextField _portInput;
        private TextField _nameInput;
        private TextField _userInput;
        private TextField _passwordInput;

        private Label _sourceLabel;
        private Label _testStatusLabel;

        private DatabaseConfig _loadedBaseConfig;
        private bool _isBusy;

        public DbSettingsPresenter(SessionManager sessionManager)
        {
            _sessionManager = sessionManager;
        }

        public void Bind(VisualElement root)
        {
            if (root == null) return;
            bool rootChanged = _boundRoot != root;
            _boundRoot = root;

            _modal = root.Q<VisualElement>("DbSettingsModal");
            _openTopButton = root.Q<Button>("OpenDbSettingsButton");
            _openBannerButton = root.Q<Button>("BannerDbSettingsButton");
            _closeButton = root.Q<Button>("CloseDbSettingsButton");
            _testButton = root.Q<Button>("TestDbConnectionButton");
            _saveButton = root.Q<Button>("SaveDbConfigButton");

            _hostInput = root.Q<TextField>("DbHostInput");
            _portInput = root.Q<TextField>("DbPortInput");
            _nameInput = root.Q<TextField>("DbNameInput");
            _userInput = root.Q<TextField>("DbUserInput");
            _passwordInput = root.Q<TextField>("DbPasswordInput");
            if (_passwordInput != null)
            {
                _passwordInput.isPasswordField = true;
            }

            _sourceLabel = root.Q<Label>("DbConfigSourceLabel");
            _testStatusLabel = root.Q<Label>("DbTestStatusLabel");

            if (!rootChanged) return;

            if (_openTopButton != null) _openTopButton.clicked += ShowModal;
            if (_openBannerButton != null) _openBannerButton.clicked += ShowModal;
            if (_closeButton != null) _closeButton.clicked += HideModal;
            if (_testButton != null) _testButton.clicked += HandleTestClicked;
            if (_saveButton != null) _saveButton.clicked += HandleSaveClicked;
        }

        public void ShowModal()
        {
            if (_modal == null) return;

            LoadCurrentConfigIntoForm();
            SetStatusMessage("Enter MySQL server details, then Test Connection or Save & Apply.", isSuccess: null);
            UiVisibilityHelper.SetVisible(_modal, true);
        }

        public void HideModal()
        {
            UiVisibilityHelper.SetVisible(_modal, false);
        }

        private void LoadCurrentConfigIntoForm()
        {
            _loadedBaseConfig = DatabaseConfigLoader.Load(out string sourceDescription);

            if (_hostInput != null) _hostInput.SetValueWithoutNotify(_loadedBaseConfig.host ?? string.Empty);
            if (_portInput != null) _portInput.SetValueWithoutNotify(_loadedBaseConfig.port.ToString());
            if (_nameInput != null) _nameInput.SetValueWithoutNotify(_loadedBaseConfig.database ?? string.Empty);
            if (_userInput != null) _userInput.SetValueWithoutNotify(_loadedBaseConfig.username ?? string.Empty);
            if (_passwordInput != null) _passwordInput.SetValueWithoutNotify(_loadedBaseConfig.password ?? string.Empty);

            if (_sourceLabel != null)
            {
                _sourceLabel.text = $"Active Source: {sourceDescription}\nUser Override File: {DatabaseConfigLoader.GetUserConfigPath()}";
            }
        }

        private bool TryBuildConfigFromForm(out DatabaseConfig config, out string validationError)
        {
            config = null;
            validationError = null;

            string host = _hostInput?.value?.Trim() ?? string.Empty;
            string portText = _portInput?.value?.Trim() ?? string.Empty;
            string dbName = _nameInput?.value?.Trim() ?? string.Empty;
            string username = _userInput?.value?.Trim() ?? string.Empty;
            string password = _passwordInput?.value ?? string.Empty;

            if (string.IsNullOrEmpty(host))
            {
                validationError = "Host / IP cannot be empty.";
                return false;
            }

            if (!int.TryParse(portText, out int port) || port < 1 || port > 65535)
            {
                validationError = "Port must be an integer between 1 and 65535 (default 3306).";
                return false;
            }

            if (string.IsNullOrEmpty(dbName))
            {
                validationError = "Database name cannot be empty.";
                return false;
            }

            if (string.IsNullOrEmpty(username))
            {
                validationError = "Username cannot be empty.";
                return false;
            }

            config = new DatabaseConfig
            {
                host = host,
                port = port,
                database = dbName,
                username = username,
                password = password,
                connectionTimeoutSeconds = _loadedBaseConfig != null ? _loadedBaseConfig.connectionTimeoutSeconds : 5,
                allowPublicKeyRetrieval = _loadedBaseConfig == null || _loadedBaseConfig.allowPublicKeyRetrieval,
                sslMode = !string.IsNullOrWhiteSpace(_loadedBaseConfig?.sslMode) ? _loadedBaseConfig.sslMode : "Preferred"
            };
            return true;
        }

        private async void HandleTestClicked()
        {
            if (_isBusy || _sessionManager == null) return;
            if (!TryBuildConfigFromForm(out DatabaseConfig config, out string validationError))
            {
                SetStatusMessage(validationError, isSuccess: false);
                return;
            }

            SetBusy(true);
            SetStatusMessage($"Testing connection to {config.host}:{config.port}/{config.database}...", isSuccess: null);

            try
            {
                DatabaseSaveResult result = await _sessionManager.TestDatabaseConnectionAsync(config);
                SetStatusMessage(result.Message, isSuccess: result.Success);
            }
            catch (Exception ex)
            {
                SetStatusMessage($"Connection test error: {ex.Message}", isSuccess: false);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void HandleSaveClicked()
        {
            if (_isBusy || _sessionManager == null) return;
            if (!TryBuildConfigFromForm(out DatabaseConfig config, out string validationError))
            {
                SetStatusMessage(validationError, isSuccess: false);
                return;
            }

            SetBusy(true);
            SetStatusMessage($"Saving config and verifying {config.host}:{config.port}/{config.database}...", isSuccess: null);

            try
            {
                DatabaseSaveResult result = await _sessionManager.SaveAndTestDatabaseConfigAsync(config);
                DatabaseConfigLoader.Load(out string updatedSource);
                if (_sourceLabel != null)
                {
                    _sourceLabel.text = $"Active Source: {updatedSource}\nUser Override File: {DatabaseConfigLoader.GetUserConfigPath()}";
                }
                SetStatusMessage(result.Message, isSuccess: result.Success);
            }
            catch (Exception ex)
            {
                SetStatusMessage($"Save error: {ex.Message}", isSuccess: false);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _testButton?.SetEnabled(!busy);
            _saveButton?.SetEnabled(!busy);
        }

        private void SetStatusMessage(string message, bool? isSuccess)
        {
            if (_testStatusLabel == null) return;
            _testStatusLabel.text = message ?? string.Empty;
            _testStatusLabel.RemoveFromClassList("db-modal-status--success");
            _testStatusLabel.RemoveFromClassList("db-modal-status--error");

            if (isSuccess == true)
            {
                _testStatusLabel.AddToClassList("db-modal-status--success");
            }
            else if (isSuccess == false)
            {
                _testStatusLabel.AddToClassList("db-modal-status--error");
            }
        }
    }
}
