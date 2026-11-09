        function registerSqlHoverProvider() {
            monaco.editor.registerCommand('minissms.viewObject', function (_, objectName, objectType) {
                window.chrome.webview.postMessage({
                    action: 'viewObjectDefinition',
                    objectName: objectName,
                    objectType: objectType
                });
            });

            monaco.editor.registerCommand('minissms.viewInsertMapping', function (_, args) {
                var payload = args;
                if (typeof payload === 'string') {
                    try {
                        payload = JSON.parse(decodeURIComponent(payload));
                    } catch (e) {
                        console.error('Failed to parse insert mapping payload', e);
                    }
                }
                window.chrome.webview.postMessage({
                    action: 'viewInsertMapping',
                    tabId: activeTabId,
                    payload: payload
                });
            });

            monaco.languages.registerHoverProvider('sql', {
                provideHover: function (model, position) {
                    var tokenInfo = getSqlTokenAtPosition(model, position);
                    if (!tokenInfo || !tokenInfo.token) {
                        return null;
                    }

                    var token = tokenInfo.token.replace(/[\[\]]/g, '');
                    var upperToken = token.toUpperCase();

                    // Check if hovering over INSERT or INTO keyword
                    if (upperToken === 'INSERT' || upperToken === 'INTO') {
                        var cursorOffset = model.getOffsetAt(position);
                        var fullSql = model.getValue();
                        var stmt = (typeof findEnclosingInsert === 'function') ? findEnclosingInsert(fullSql, cursorOffset) : null;
                        if (stmt && stmt.columns && stmt.columns.length > 0) {
                            var colCount = stmt.columns.length;
                            var valCount = stmt.values.length;
                            var mismatch = colCount !== valCount;
                            var statusBadge = mismatch
                                ? "⚠️ **Mismatch:** " + colCount + " columns vs " + valCount + " values (" + Math.abs(colCount - valCount) + " diff)"
                                : "✓ **" + colCount + " Columns Mapped** (" + (stmt.isSelect ? "SELECT source" : "VALUES source") + ")";

                            var commandArgs = encodeURIComponent(JSON.stringify({
                                tableName: stmt.tableName || 'Table',
                                columns: stmt.columns.map(function(c) {
                                    var p = model.getPositionAt(c.start);
                                    return { name: c.name, lineNumber: p.lineNumber, start: c.start, end: c.end };
                                }),
                                values: stmt.values.map(function(v) {
                                    var p = model.getPositionAt(v.start);
                                    return { text: v.text, lineNumber: p.lineNumber, start: v.start, end: v.end };
                                }),
                                isSelect: stmt.isSelect
                            }));

                            return {
                                range: tokenInfo.range,
                                contents: [{
                                    value: "### 📥 INSERT Statement\n" +
                                           "**Target Table:** `" + (stmt.tableName || 'Table') + "`  \n" +
                                           statusBadge + "\n\n" +
                                           "[View Column Mapping](command:minissms.viewInsertMapping?" + commandArgs + ")",
                                    isTrusted: true
                                }]
                            };
                        }
                    }

                    var columnInfo = findColumnHoverInfo(token, model.getValue());
                    if (columnInfo) {
                        var isNullable = columnInfo.info.isNullable ?? columnInfo.info.IsNullable;
                        var isIdentity = columnInfo.info.isIdentity ?? columnInfo.info.IsIdentity;
                        var isPrimaryKey = columnInfo.info.isPrimaryKey ?? columnInfo.info.IsPrimaryKey;
                        var dataType = columnInfo.info.dataType || columnInfo.info.DataType;
                        var flags = [];
                        flags.push(isNullable ? "NULL" : "NOT NULL");
                        if (isIdentity) flags.push("IDENTITY");
                        if (isPrimaryKey) flags.push("PRIMARY KEY");
                        return {
                            range: tokenInfo.range,
                            contents: [{
                                value: "**Column:** `" + columnInfo.name + "`  \n" +
                                    "**Type:** `" + dataType + "`  \n" +
                                    flags.join(" · ")
                            }]
                        };
                    }

                    var objectInfo = findObjectHoverInfo(token);
                    if (!objectInfo) {
                        return null;
                    }

                    var commandArgs = encodeURIComponent(JSON.stringify([
                        objectInfo.name,
                        objectInfo.type
                    ]));

                    // If hovering over a table that is target of an active INSERT statement, add mapping link as well
                    var insertMappingLink = "";
                    if (typeof findEnclosingInsert === 'function') {
                        var cursorOffset = model.getOffsetAt(position);
                        var stmtObj = findEnclosingInsert(model.getValue(), cursorOffset);
                        if (stmtObj && stmtObj.columns && stmtObj.columns.length > 0) {
                            var insertArgs = encodeURIComponent(JSON.stringify({
                                tableName: stmtObj.tableName || objectInfo.name,
                                columns: stmtObj.columns.map(function(c) {
                                    var p = model.getPositionAt(c.start);
                                    return { name: c.name, lineNumber: p.lineNumber, start: c.start, end: c.end };
                                }),
                                values: stmtObj.values.map(function(v) {
                                    var p = model.getPositionAt(v.start);
                                    return { text: v.text, lineNumber: p.lineNumber, start: v.start, end: v.end };
                                }),
                                isSelect: stmtObj.isSelect
                            }));
                            insertMappingLink = "  \n\n[View Column Mapping](command:minissms.viewInsertMapping?" + insertArgs + ")";
                        }
                    }

                    return {
                        range: tokenInfo.range,
                        contents: [{
                            value: "**" + objectInfo.label + ":** `" + objectInfo.name + "`  \n\n" +
                                "[View Schema / Definition](command:minissms.viewObject?" + commandArgs + ")" + insertMappingLink,
                            isTrusted: true
                        }]
                    };
                }
            });
        }
