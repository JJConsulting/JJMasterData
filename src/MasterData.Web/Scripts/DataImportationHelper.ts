class DataImportationHelper {
    private static insertCount = 0;
    private static updateCount = 0;
    private static deleteCount = 0;
    private static ignoreCount = 0;
    private static errorCount = 0;

    private static pasteEventListener;
    private static progressVerifications = new Map<string, number>();

    private static setSpinner() {
        const target = document.getElementById('data-importation-spinner');
        if (!target || target.childElementCount > 0)
            return;
        
        const spinnerDiv = document.createElement('div');
        spinnerDiv.classList.add('spinner-border','text-primary','spinner-border-lg',);
        spinnerDiv.setAttribute('role', 'status');
        const spanElement = document.createElement('span');
        spanElement.classList.add('visually-hidden');
        spanElement.textContent = 'Loading...';
        spinnerDiv.appendChild(spanElement);
        target.append(spinnerDiv);
    }

    private static checkProgress(componentName, importationRouteContext, intervalId: number) {
        showSpinnerOnPost = false;

        const urlBuilder = new UrlBuilder()
        urlBuilder.addQueryParameter("routeContext", importationRouteContext)
        urlBuilder.addQueryParameter("dataImportationOperation", "checkProgress")
        urlBuilder.addQueryParameter("componentName", componentName)
        urlBuilder.addQueryParameter("jobId", DataImportationHelper.getJobId(componentName))
        const url = urlBuilder.build()
        
        
        
        fetch(url, {
            method: 'GET',
            cache: 'no-cache',
            headers: {
                'Content-Type': 'application/json',
            },
        })
            .then(response => response.json())
            .then(result => {
                const processMessageDiv = document.querySelector<HTMLElement>("#process-status");
                if (processMessageDiv) {
                    processMessageDiv.style.display = "";
                }

                const progressBar = document.querySelector<HTMLElement>(".progress-bar");
                if (progressBar) {
                    progressBar.style.width = result.PercentProcess + "%";
                    progressBar.textContent = result.PercentProcess + "%";
                }

                const processMessage = document.querySelector<HTMLElement>("#process-message");
                if (processMessage) {
                    processMessage.textContent = result.Message;
                }

                const startDateLabel = document.querySelector<HTMLElement>("#start-date-label");
                if (startDateLabel) {
                    startDateLabel.textContent = result.StartDate;
                }
                if (result.Insert > 0) {
                    document.querySelector<HTMLElement>("#lblInsert").style.display = "";
                    if (result.PercentProcess === 100) {
                        document.querySelector("#lblInsertCount").textContent = result.Insert;
                    } else {
                        jjutil.animateValue("lblInsertCount", DataImportationHelper.insertCount, result.Insert, 1000);
                    }
                    DataImportationHelper.insertCount = result.Insert;
                }

                if (result.Update > 0) {
                    document.querySelector<HTMLElement>("#lblUpdate").style.display = "";
                    if (result.PercentProcess === 100) {
                        document.querySelector("#lblUpdateCount").textContent = result.Update;
                    } else {
                        jjutil.animateValue("lblUpdateCount", DataImportationHelper.updateCount, result.Update, 1000);
                    }
                    DataImportationHelper.updateCount = result.Update;
                }

                if (result.Delete > 0) {
                    document.querySelector<HTMLElement>("#lblDelete").style.display = "";
                    if (result.PercentProcess === 100) {
                        document.querySelector("#lblDeleteCount").textContent = result.Delete;
                    } else {
                        jjutil.animateValue("lblDeleteCount", DataImportationHelper.deleteCount, result.Delete, 1000);
                    }
                    DataImportationHelper.deleteCount = result.Delete;
                }

                if (result.Ignore > 0) {
                    document.querySelector<HTMLElement>("#lblIgnore").style.display = "";
                    if (result.PercentProcess === 100) {
                        document.querySelector("#lblIgnoreCount").textContent = result.Ignore;
                    } else {
                        jjutil.animateValue("lblIgnoreCount", DataImportationHelper.ignoreCount, result.Ignore, 1000);
                    }
                    DataImportationHelper.ignoreCount = result.Ignore;
                }

                if (result.Error > 0) {
                    document.querySelector<HTMLElement>("#lblError").style.display = "";
                    if (result.PercentProcess === 100) {
                        document.querySelector("#lblErrorCount").textContent = result.Error;
                    } else {
                        jjutil.animateValue("lblErrorCount", DataImportationHelper.errorCount, result.Error, 1000);
                    }
                    DataImportationHelper.errorCount = result.Error;
                }

                if (!result.IsProcessing) {
                    clearInterval(intervalId)
                    DataImportationHelper.progressVerifications.delete(componentName);
                    DataImportationHelper.setActionProcessing(componentName, false);
                    
                    const urlBuilder = new UrlBuilder();
                    urlBuilder.addQueryParameter("routeContext", importationRouteContext)
                    urlBuilder.addQueryParameter("dataImportationOperation", "log")
                    urlBuilder.addQueryParameter("jobId", DataImportationHelper.getJobId(componentName))

                    postFormValues({
                        url: urlBuilder.build(), success: html => {
                            $(DataImportationModal.getInstance().modalElement)
                                .off('hidden.bs.modal.importation')
                                .one('hidden.bs.modal.importation', DataImportationModal.refreshGrid);
                            document.querySelector<HTMLInputElement>("#" + componentName).innerHTML = html;
                        }
                    })

          
                }
            })
            .catch(error => {
                console.error('Error fetching data:', error);
            });
    }

    static show(componentName: string, modalTitle: string, routeContext: string, refreshGrid: () => void) {
        DataImportationModal.refreshGrid = refreshGrid;
        const urlBuilder = new UrlBuilder();
        urlBuilder.addQueryParameter("routeContext", routeContext);
        const requestOptions = getRequestOptions();
        
        DataImportationModal.getInstance().showUrl({
            url: urlBuilder.build(),
            requestOptions: requestOptions
        }, modalTitle, ModalSize.ExtraLarge).then(_ => {
            DataImportationHelper.addPasteListener(componentName, routeContext);
            UploadAreaListener.listenFileUpload()
        })
    }
    
    static async copyErrors(button: HTMLElement) {
        const section = button.closest(".jj-import-details__errors");
        if (!section)
            return;

        const text = Array.from(section.querySelectorAll(".jj-import-details__error-list li"))
            .map(item => item.textContent ?? "")
            .join("\n");

        try {
            await navigator.clipboard.writeText(text);
        } catch {
            const textArea = document.createElement("textarea");
            textArea.value = text;
            textArea.style.position = "fixed";
            textArea.style.opacity = "0";
            document.body.appendChild(textArea);
            textArea.select();
            document.execCommand("copy");
            textArea.remove();
        }

        const icon = button.querySelector(".fa-copy");
        if (icon) {
            icon.classList.replace("fa-copy", "fa-check");
            setTimeout(() => icon.classList.replace("fa-check", "fa-copy"), 1500);
        }
    }

    static back(componentName: string, routeContext: string){
        const urlBuilder = new UrlBuilder();
        urlBuilder.addQueryParameter("routeContext", routeContext);
        postFormValues({url:urlBuilder.build(), success: html => {
            document.querySelector<HTMLInputElement>("#" + componentName).innerHTML = html;
            DataImportationHelper.addPasteListener(componentName, routeContext);
            UploadAreaListener.listenFileUpload()
        }})
    }

    static showLog(componentName, routeContext) {
        const urlBuilder = new UrlBuilder();
        urlBuilder.addQueryParameter("routeContext", routeContext);
        urlBuilder.addQueryParameter("dataImportationOperation", "log");
        urlBuilder.addQueryParameter("jobId", DataImportationHelper.getJobId(componentName));
        postFormValues({
            url: urlBuilder.build(), success: html => {
                DataImportationHelper.removePasteListener();
                document.querySelector<HTMLInputElement>("#" + componentName).innerHTML = html;
            }
        })
    }

    static startProgressVerification(componentName, routeContext) {

        DataImportationHelper.setSpinner();
        DataImportationHelper.setActionProcessing(componentName, true);

        if (DataImportationHelper.progressVerifications.has(componentName))
            return;

        let intervalId = setInterval(function () {
            DataImportationHelper.checkProgress(componentName, routeContext, intervalId);
        }, 3000);
        DataImportationHelper.progressVerifications.set(componentName, intervalId);
        DataImportationHelper.checkProgress(componentName, routeContext, intervalId);

    }

    private static setActionProcessing(componentName: string, isProcessing: boolean) {
        const button = Array.from(document.querySelectorAll<HTMLElement>('[onclick*="DataImportationHelper.show"]'))
            .find(element => element.getAttribute('onclick')?.includes(`'${componentName}'`));
        if (!button)
            return;

        button.setAttribute('aria-busy', isProcessing.toString());
        const gridName = componentName.endsWith('-importation')
            ? componentName.substring(0, componentName.length - '-importation'.length)
            : componentName;
        const indicatorId = `data-importation-action-spinner-${gridName}`;
        const existingIndicator = document.getElementById(indicatorId);
        if (!isProcessing) {
            existingIndicator?.remove();
            button.querySelector('.data-importation-action-indicator')?.remove();
            return;
        }

        if (existingIndicator || button.querySelector('.data-importation-action-indicator'))
            return;

        const indicator = document.createElement('span');
        indicator.id = indicatorId;
        indicator.classList.add('spinner-border', 'data-operation-action-indicator', 'data-importation-action-indicator');
        indicator.setAttribute('role', 'status');
        indicator.setAttribute('aria-hidden', 'true');
        button.appendChild(indicator);
    }

    static help(componentName, routeContext) {
        const urlBuilder = new UrlBuilder();
        urlBuilder.addQueryParameter("routeContext", routeContext);
        urlBuilder.addQueryParameter("dataImportationOperation", "help");
        postFormValues({
            url: urlBuilder.build(), success: html => {
                DataImportationHelper.removePasteListener();
                document.querySelector<HTMLInputElement>("#" + componentName).innerHTML = html;
            }
        })
    }

    static stop(componentName, routeContext, stopLabel) {
        showSpinnerOnPost = false;

        const urlBuilder = new UrlBuilder()
        urlBuilder.addQueryParameter("routeContext", routeContext)
        urlBuilder.addQueryParameter("dataImportationOperation", "stop")
        urlBuilder.addQueryParameter("componentName", componentName)
        urlBuilder.addQueryParameter("jobId", DataImportationHelper.getJobId(componentName))
        const url = urlBuilder.build()

        fetch(url).then(response => response.json()).then(data => {
            if (data.isProcessing === false) {
                document.getElementById("divMsgProcess").innerHTML = stopLabel;
            }
        });
    }

    static addPasteListener(componentName: string, routeContext: string) {
        DataImportationHelper.pasteEventListener = function onPaste(e) {
            DataImportationHelper.removePasteListener();
            let pastedText = undefined;
            if (window.clipboardData && window.clipboardData.getData) { // IE 
                pastedText = window.clipboardData.getData("Text");
            } else if (e.clipboardData && e.clipboardData.getData) {
                pastedText = e.clipboardData.getData("text/plain");
            }
            e.preventDefault();
            if (pastedText != undefined) {
                const urlBuilder = new UrlBuilder();
                urlBuilder.addQueryParameter("routeContext", routeContext)
                urlBuilder.addQueryParameter("dataImportationOperation", "processPastedText")
                const formData = new FormData(getMasterDataForm());
                const pastedFile = new Blob([pastedText], {type: "text/tab-separated-values"});
                formData.append("pastedFile", pastedFile, "clipboard.tsv");

                postContent({
                    url: urlBuilder.build(), success: html => {
                        document.querySelector<HTMLInputElement>("#" + componentName).innerHTML = html;
                        DataImportationHelper.startProgressVerification(componentName, routeContext);
                    }
                }, formData)
            }
            return false;
        }

        document.addEventListener("paste", DataImportationHelper.pasteEventListener, {once: true});
    }
    
    static uploadCallback(componentName: string, routeContext: string, jobId: string){
        const urlBuilder = new UrlBuilder();
        urlBuilder.addQueryParameter("routeContext", routeContext)
        urlBuilder.addQueryParameter("dataImportationOperation", "loading")
        urlBuilder.addQueryParameter("jobId", jobId)

        postFormValues({
            url: urlBuilder.build(),
            success: html => {
                document.querySelector<HTMLInputElement>("#" + componentName).innerHTML = html;
                DataImportationHelper.startProgressVerification(componentName, routeContext)
            }
        })
    }

    static removePasteListener() {
        if (DataImportationHelper.pasteEventListener) {
            document.removeEventListener("paste", DataImportationHelper.pasteEventListener);
        }
    }

    private static getJobId(componentName: string): string {
        return document.querySelector<HTMLInputElement>(`#${componentName}-import-job-id`)?.value ?? "";
    }
}
