class DataDictionaryUtils {
    static sortAction(context: string, url: string, errorMessage: string): void {
        $("#sortable-" + context).sortable({
            update: function () {
                const order = $(this)
                    .sortable('toArray')
                    .map((id) => id.startsWith(context + "_") ? id.substring((context + "_").length) : id);
                const formData = new FormData();
                formData.append('fieldsOrder', order);
                formData.append('context', context);
                fetch(url, {
                    method: 'POST',
                    headers: getRequestHeaders(),
                    body: formData,
                })
                    .then(function (response) {
                        return response.json();
                    })
                    .then(function (data) {
                        if (!data.success) {
                            messageBox.show('JJMasterData', errorMessage, 4);
                        }
                    });
            }
        });
    }

    static toggleActionEnabled(visibility: boolean, url: string, errorMessage: string, actionKey?: string, source?: string): void {
        const formData = new FormData();
        formData.append('visibility', visibility.toString());
        fetch(url, {
            method: "POST",
            headers: getRequestHeaders(),
            body: formData,
        })
            .then(response => response.json())
            .then(data => {
                if (!data.success) {
                    messageBox.show("JJMasterData", errorMessage, 4);
                    return;
                }
                DataDictionaryUtils.syncLoadedActionVisibility(visibility, actionKey, source);
            })
    }

    // Keeps the loaded action form in sync, otherwise saving it would overwrite the toggled visibility.
    private static syncLoadedActionVisibility(visibility: boolean, actionKey?: string, source?: string): void {
        if (!actionKey || !source) {
            return;
        }

        const listItem = document.getElementById(actionKey);
        if (!listItem?.classList.contains("active")) {
            return;
        }

        const visibleExpression = document.querySelector<HTMLInputElement>(
            `#action-details-${source} input[name="VisibleExpression"]`);
        if (visibleExpression) {
            visibleExpression.value = visibility ? "val:1" : "val:0";
        }
    }

    static exportElement(id, url, validationMessage) {
        const values = document.querySelector<HTMLInputElement>('#grid-view-selected-rows-' + id).value;
        
        if (values === "") {
            messageBox.show("JJMasterData", validationMessage, 3);
            return false;
        }
        
        SpinnerOverlay.show();
        const requestOptions = getRequestOptions();

        fetch(url, requestOptions).then(async response=>{
            const blob = await response.blob()
            const contentDisposition = response.headers.get('Content-Disposition');
            const fileNameMatch = /filename="(.*)"/.exec(contentDisposition);
            const fileName = fileNameMatch[1];
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = fileName;
            a.click();
            window.URL.revokeObjectURL(url);
            SpinnerOverlay.hide()
        });
    }
    
    static async showAbout(url) {
        await OffcanvasHelper.showOffcanvas("about-offcanvas",url);
    }
}
